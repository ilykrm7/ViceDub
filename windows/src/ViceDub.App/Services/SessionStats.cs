// SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;
using CouchSubs.Core;

namespace ViceDub.App.Services;

/// <summary>Seslendirilen bir cümle: altyazının gelişinden sesin hazır olmasına kadar geçen süre.</summary>
public sealed record DubReport(DateTime At, int Milliseconds, string Voice, string Excerpt);

/// <summary>
/// Canlı ekranın sayıları: ses gecikmesi, atlanan ve tekrar engellenen cümleler, Gemini ile yerel çevirinin payı.
/// Altyazı günlüğüne yazılan satırlardan çıkarılır (<see cref="SubtitleLog.Written"/>); motora ayrıca kanca gerekmez.
/// </summary>
public sealed partial class SessionStats : IDisposable
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    private readonly object gate = new();
    private readonly List<DubReport> dubs = [];
    private readonly List<(DateTime At, int Ms)> gemini = [];
    private readonly List<DateTime> local = [];
    private readonly List<DateTime> skipped = [];
    private readonly List<DateTime> repeated = [];
    private readonly Action<Action> post;
    private int pending;

    /// <summary>Sayılar değişti (arayüz iş parçacığında, art arda gelenler tek bildirime iner).</summary>
    public event Action? Changed;

    public SessionStats(Action<Action> post)
    {
        this.post = post;
        SubtitleLog.Written += OnLine;
    }

    public void Dispose() => SubtitleLog.Written -= OnLine;

    [GeneratedRegex(@"^Dublaj: ses hazır (\d+) ms \(([^)]+)\) ""(.*)""$")]
    private static partial Regex Ready();

    [GeneratedRegex(@" çeviri:gemini\S* (\d+) ms")]
    private static partial Regex Gemini();

    internal void OnLine(string line)
    {
        var now = DateTime.Now;
        lock (gate)
        {
            if (Ready().Match(line) is { Success: true } ready)
                dubs.Add(new DubReport(now, int.Parse(ready.Groups[1].Value), ready.Groups[2].Value, ready.Groups[3].Value.TrimEnd('…')));
            else if (Gemini().Match(line) is { Success: true } online)
                gemini.Add((now, int.Parse(online.Groups[1].Value)));
            else if (line.Contains(" çeviri:opus", StringComparison.Ordinal))
                local.Add(now);
            else if (line.StartsWith("Dublaj: az önce okundu", StringComparison.Ordinal))
                repeated.Add(now);
            else if (line.StartsWith("Dublaj", StringComparison.Ordinal) && line.Contains("atlandı", StringComparison.Ordinal))
                skipped.Add(now);
            else return;
            if (dubs.Count > 2000) dubs.RemoveRange(0, 1000);
        }
        // Bir altyazı birkaç satır yazdırır; arayüz bir kez yenilenir.
        if (Interlocked.Exchange(ref pending, 1) == 0)
            post(() =>
            {
                Interlocked.Exchange(ref pending, 0);
                Changed?.Invoke();
            });
    }

    /// <summary>Son <see cref="Window"/> içindeki sayılar.</summary>
    public Snapshot Take()
    {
        var since = DateTime.Now - Window;
        lock (gate)
        {
            // Önbellekten gelen ses (birkaç ms) gecikmeye sayılmaz.
            var made = dubs.Where(d => d.At >= since && d.Milliseconds > 5).Select(d => d.Milliseconds).ToList();
            var sorted = made.Order().ToList();
            var online = gemini.Where(g => g.At >= since).Select(g => g.Ms).Order().ToList();
            return new Snapshot(
                Median(sorted), Percentile(sorted, 0.9), made.TakeLast(24).ToList(),
                skipped.Count(t => t >= since), repeated.Count(t => t >= since),
                online.Count, Median(online), local.Count(t => t >= since),
                dubs.Count);
        }
    }

    /// <summary>Türkçe cümleyi seslendiren son raporun süresi (günlükteki alıntı cümlenin başıdır); yoksa null.</summary>
    public int? DubbingTimeFor(string turkish)
    {
        lock (gate)
        {
            for (var i = dubs.Count - 1; i >= 0 && i >= dubs.Count - 60; i--)
            {
                var excerpt = dubs[i].Excerpt;
                if (excerpt.Length >= 2 && turkish.Contains(excerpt, StringComparison.Ordinal)) return dubs[i].Milliseconds;
            }
            return null;
        }
    }

    private static int? Median(List<int> sorted) => sorted.Count == 0 ? null : sorted[sorted.Count / 2];

    private static int? Percentile(List<int> sorted, double p) => sorted.Count == 0 ? null : sorted[Math.Min(sorted.Count - 1, (int)(sorted.Count * p))];

    public sealed record Snapshot(int? MedianMs, int? SlowMs, IReadOnlyList<int> Recent, int Skipped, int Repeated,
                                  int GeminiCount, int? GeminiMs, int LocalCount, int TotalLines);
}
