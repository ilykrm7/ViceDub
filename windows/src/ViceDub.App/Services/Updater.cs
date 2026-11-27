// SPDX-License-Identifier: AGPL-3.0-only

using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using CouchSubs.Shell;

namespace ViceDub.App.Services;

/// <summary>
/// GitHub Releases'tan güncelleme. Velopack kurulumu yerinde durur (kaldırma kancası, paket kimliği); indirme ise
/// yayınlanan ViceDub-Setup.exe ve SHA256SUMS.txt üzerinden gider. Veri klasörüne, ses modellerine ve ayarlara dokunulmaz:
/// dosya yalnız geçici klasöre iner, özeti tutarsa kurulum başlatılır ve uygulama kapanır.
/// Jeton yok. Depo gizliyse veya ağ yoksa denetim null döner.
/// </summary>
internal sealed class Updater : IUpdater
{
    public const string Repository = "https://github.com/ilykrm7/ViceDub";
    private readonly HttpClient http;
    private ReleaseOffer? offer;

    public Updater(HttpMessageHandler? handler = null)
    {
        http = handler is null ? new HttpClient() : new HttpClient(handler);
        http.Timeout = TimeSpan.FromMinutes(30);
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ViceDub");
    }

    /// <summary>Kurulum dosyası her kopyada çalıştırılabilir; zip'ten açılan da aynı yolu kullanır.</summary>
    public bool CanUpdateItself => true;
    public Uri DownloadPage { get; } = new($"{Repository}/releases/latest");

    public async Task<string?> CheckAsync()
    {
        try
        {
            using var response = await http.GetAsync("https://api.github.com/repos/ilykrm7/ViceDub/releases/latest");
            if (!response.IsSuccessStatusCode) return null;
            var parsed = ReleaseFeed.ParseLatest(await response.Content.ReadAsStringAsync());
            if (parsed is null || !AppVersion.IsNewer(parsed.Version, AppVersion.Current(typeof(Updater).Assembly)))
            {
                offer = null;
                return null;
            }
            offer = parsed;
            return parsed.Version;
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
                                          or InvalidOperationException)
        {
            return null;
        }
    }

    public async Task InstallAsync(IProgress<double> progress)
    {
        if (offer is null) await CheckAsync();
        if (offer is not { } release) throw new IOException("Yeni sürüm bulunamadı.");
        var directory = Path.Combine(Path.GetTempPath(), "ViceDub-update");
        Directory.CreateDirectory(directory);
        var sumsPath = Path.Combine(directory, ReleaseFeed.ChecksumName);
        var setupPath = Path.Combine(directory, ReleaseFeed.InstallerName);
        await DownloadAsync(release.ChecksumUrl, sumsPath, progress, 0, 0.02);
        var expected = ReleaseChecksum.HashFor(await File.ReadAllTextAsync(sumsPath));
        if (expected is null) throw new IOException("Sürümdeki SHA-256 dosyası kurulum özetini içermiyor.");
        await DownloadAsync(release.SetupUrl, setupPath, progress, 0.02, 1);
        string actual;
        await using (var stream = File.OpenRead(setupPath))
            actual = Convert.ToHexString(await SHA256.HashDataAsync(stream)).ToLowerInvariant();
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
        {
            try { File.Delete(setupPath); } catch (IOException) { }
            throw new IOException("Kurulum dosyasının SHA-256 özeti tutmuyor.");
        }
        Process.Start(new ProcessStartInfo(setupPath) { UseShellExecute = true });
    }

    private async Task DownloadAsync(string url, string path, IProgress<double> progress, double from, double to)
    {
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;
        await using var input = await response.Content.ReadAsStreamAsync();
        await using var output = File.Create(path);
        var buffer = new byte[81920];
        long read = 0;
        int count;
        while ((count = await input.ReadAsync(buffer)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, count));
            read += count;
            if (total is > 0)
                progress.Report(from + (to - from) * read / total.Value);
        }
    }
}
