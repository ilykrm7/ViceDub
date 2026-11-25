// SPDX-License-Identifier: AGPL-3.0-only

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CouchSubs.Core;
using CouchSubs.Core.Dubbing;

namespace CouchSubs.Shell;

public sealed class LocalTtsException(string message) : Exception(message);

/// <summary>
/// Ses motoru henüz açılıyor (model yükleniyor): satır beklemeden atlanır. Yedek sese düşülmez, uyarı da gösterilmez;
/// yoksa açılıştaki ~30 sn boyunca her cümle zaman aşımını bekleyip sırayı tıkar.
/// </summary>
public sealed class SpeechEngineStartingException() : Exception("ses motoru hazırlanıyor");

/// <summary>Yerel ses sunucusunun yeri.</summary>
/// <param name="Python">VoiceStudio'nun Python ortamı (torch + omnivoice kurulu).</param>
/// <param name="Script">Uygulamayla gelen omnivoice\server.py.</param>
/// <param name="VoicesDirectory">Tasarlanan seslerin örnek kayıtları (sesler yeniden açılışta da aynı kalsın).</param>
/// <param name="HfHome">Modelin indirildiği Hugging Face klasörü; null ise varsayılan.</param>
public sealed record LocalTtsConfig(string Python, string Script, string VoicesDirectory, string? HfHome);

/// <summary>Yerel dublaj modeli: adım sayısı ayarlardan gelir (kalite/hız).</summary>
public interface ILocalDubbingModel : IDubbingModel
{
    int Steps { get; set; }
}

/// <summary>
/// Yerel OmniVoice sunucusu (windows/omnivoice-server/server.py): ilk kullanımda açılır, modeli ekran kartına bir kez
/// yükler (~10 sn), uygulama kapanınca kapanır. Yalnız 127.0.0.1'i dinler.
/// </summary>
public sealed class OmniVoiceBackend(LocalTtsConfig config, Func<int> steps) : ISpeechBackend, IPacedSpeech, IBatchSpeech, IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(60) };
    private readonly Queue<string> output = new();
    private Process? process;
    private int port;
    /// <summary>Sunucu modeli yükledi ve /health 200 döndü.</summary>
    private volatile bool ready;

    public string DisplayName => "Yerel ses";

    /// <summary>Ses, tarifi, tohumu, örnek cümlesi ve adım sayısı önbellek anahtarına girer: biri değişince eski kayıt kullanılmaz.</summary>
    public string CacheIdentity(string voice) => CacheIdentity(voice, SpeechPace.Calm(steps()));

    public string CacheIdentity(string voice, SpeechPace pace)
    {
        var known = OmniVoices.Find(voice);
        var reference = known?.Reference is { } text ? "|" + text : "";
        var count = pace.Steps > 0 ? pace.Steps : steps();
        var speed = pace.Speed > 1 ? $"|x{pace.Speed:0.00}" : "";
        return $"omnivoice|{voice}|{known?.Instruct}|{known?.Seed}|{count}{reference}{speed}";
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (process is { HasExited: false }) return;
            await LaunchAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }

    public Task<byte[]> SynthesizeAsync(string text, string voice, CancellationToken cancellationToken = default) =>
        SynthesizeAsync(text, voice, SpeechPace.Calm(steps()), cancellationToken);

    public async Task<byte[]> SynthesizeAsync(string text, string voice, SpeechPace pace, CancellationToken cancellationToken = default)
    {
        return await PostAsync("/tts", Item(text, voice, pace), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<byte[]>?> SynthesizeBatchAsync(IReadOnlyList<(string Text, string Voice, SpeechPace Pace)> items, CancellationToken cancellationToken = default)
    {
        if (items.Count < 2) return null;
        var list = new JsonArray();
        foreach (var (text, voice, pace) in items) list.Add(Item(text, voice, pace));
        try
        {
            return await PostBatchAsync(list, cancellationToken).ConfigureAwait(false);
        }
        catch (LocalTtsException error)
        {
            SubtitleLog.Write($"Dublaj: toplu üretim reddedildi ({error.Message})");
            return null;
        }
    }

    private JsonObject Item(string text, string voice, SpeechPace pace)
    {
        EnsureReady();
        var known = OmniVoices.Find(voice) ?? throw new LocalTtsException($"bilinmeyen ses: {voice}");
        var body = new JsonObject
        {
            ["text"] = text,
            ["voice"] = known.Name,
            ["instruct"] = known.Instruct,
            ["seed"] = known.Seed,
            ["steps"] = pace.Steps > 0 ? pace.Steps : steps(),
            ["speed"] = pace.Speed > 0 ? pace.Speed : 1,
        };
        if (known.Reference is { } reference) body["ref"] = reference;
        return body;
    }

    private void EnsureReady()
    {
        if (ready && process is { HasExited: false }) return;
        ready = false;
        // Açılış sürüyorsa ya da sunucu kapandıysa arka planda başlatılır; bu cümle beklemez.
        _ = StartAsync(CancellationToken.None).ContinueWith(task => _ = task.Exception, TaskScheduler.Default);
        throw new SpeechEngineStartingException();
    }

    private async Task<byte[]> PostAsync(string path, JsonObject body, CancellationToken cancellationToken)
    {
        using var content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        using var response = await http.PostAsync($"http://127.0.0.1:{port}{path}", content, cancellationToken).ConfigureAwait(false);
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) throw new LocalTtsException("yerel ses sunucusu: " + ErrorOf(bytes));
        return bytes;
    }

    private async Task<IReadOnlyList<byte[]>> PostBatchAsync(JsonArray items, CancellationToken cancellationToken)
    {
        EnsureReady();
        using var content = new StringContent(new JsonObject { ["items"] = items }.ToJsonString(), Encoding.UTF8, "application/json");
        using var response = await http.PostAsync($"http://127.0.0.1:{port}/tts_batch", content, cancellationToken).ConfigureAwait(false);
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) throw new LocalTtsException("yerel ses sunucusu: " + ErrorOf(bytes));
        var wavs = JsonNode.Parse(bytes)?["wavs"]?.AsArray();
        if (wavs is null || wavs.Count != items.Count) throw new LocalTtsException("toplu yanıt eksik");
        return [.. wavs.Select(node => Convert.FromBase64String(node!.GetValue<string>()))];
    }

    public ValueTask DisposeAsync()
    {
        try
        {
            if (process is { HasExited: false }) process.Kill(entireProcessTree: true);
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        process?.Dispose();
        process = null;
        http.Dispose();
        return ValueTask.CompletedTask;
    }

    private async Task LaunchAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(config.Python)) throw new LocalTtsException($"Python bulunamadı: {config.Python}");
        if (!File.Exists(config.Script)) throw new LocalTtsException($"Ses sunucusu bulunamadı: {config.Script}");
        port = FreePort();
        var start = new ProcessStartInfo(config.Python)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in new[] { config.Script, "--port", port.ToString(), "--voices", config.VoicesDirectory })
            start.ArgumentList.Add(argument);
        start.Environment["PYTHONIOENCODING"] = "utf-8";
        start.Environment["PYTHONUNBUFFERED"] = "1";
        start.Environment["HF_HUB_DISABLE_TELEMETRY"] = "1";
        if (config.HfHome is { Length: > 0 } hfHome)
        {
            start.Environment["HF_HOME"] = hfHome;
            // Model indirilmişse ağa hiç çıkılmaz (açılış hızlanır, internet yokken de çalışır).
            if (Directory.Exists(Path.Combine(hfHome, "hub", "models--k2-fsa--OmniVoice"))) start.Environment["HF_HUB_OFFLINE"] = "1";
        }
        Process started;
        try
        {
            started = Process.Start(start) ?? throw new LocalTtsException("yerel ses sunucusu başlamadı");
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            throw new LocalTtsException($"yerel ses sunucusu başlamadı: {error.Message}");
        }
        void Keep(object? _, DataReceivedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(e.Data)) return;
            lock (output)
            {
                output.Enqueue(e.Data.Trim());
                while (output.Count > 12) output.Dequeue();
            }
        }
        started.OutputDataReceived += Keep;
        started.ErrorDataReceived += Keep;
        started.BeginOutputReadLine();
        started.BeginErrorReadLine();
        process = started;
        ChildProcessGuard.Attach(started);
        SubtitleLog.Write($"Dublaj: yerel ses sunucusu açılıyor (127.0.0.1:{port})");

        var deadline = DateTime.UtcNow.AddSeconds(180);
        while (DateTime.UtcNow < deadline)
        {
            if (started.HasExited) throw new LocalTtsException($"yerel ses sunucusu kapandı (çıkış kodu {started.ExitCode}): {LastLine()}");
            try
            {
                using var response = await http.GetAsync($"http://127.0.0.1:{port}/health", cancellationToken).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.OK)
                {
                    SubtitleLog.Write("Dublaj: yerel ses sunucusu hazır: " + LastLine());
                    // Bütün seslerin klon örnekleri arka planda hazırlanır; karakterin ilk cümlesi ses tasarımını beklemez.
                    var voices = new JsonArray([.. OmniVoices.All.Select(voice => (JsonNode)new JsonObject
                    {
                        ["voice"] = voice.Name, ["instruct"] = voice.Instruct, ["seed"] = voice.Seed, ["ref"] = voice.Reference,
                    })]);
                    using var warm = new StringContent(new JsonObject { ["voices"] = voices }.ToJsonString(), Encoding.UTF8, "application/json");
                    try { (await http.PostAsync($"http://127.0.0.1:{port}/warm", warm, cancellationToken).ConfigureAwait(false)).Dispose(); }
                    catch (HttpRequestException) { }
                    ready = true;
                    return;
                }
                if (response.StatusCode == HttpStatusCode.InternalServerError)
                    throw new LocalTtsException("model yüklenemedi: " + ErrorOf(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false)));
            }
            catch (HttpRequestException) { /* henüz dinlemiyor */ }
            await Task.Delay(300, cancellationToken).ConfigureAwait(false);
        }
        throw new LocalTtsException("yerel ses sunucusu 3 dakikada hazır olmadı: " + LastLine());
    }

    private string LastLine()
    {
        lock (output) return output.LastOrDefault(line => !line.Contains("Warning", StringComparison.OrdinalIgnoreCase)) ?? "";
    }

    private static string ErrorOf(byte[] body)
    {
        try { return JsonNode.Parse(body)?["error"]?.GetValue<string>() ?? Encoding.UTF8.GetString(body); }
        catch (JsonException) { return Encoding.UTF8.GetString(body.AsSpan(0, Math.Min(300, body.Length))); }
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var free = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return free;
    }
}
