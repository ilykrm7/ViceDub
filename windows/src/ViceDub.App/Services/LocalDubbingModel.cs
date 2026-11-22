// SPDX-License-Identifier: AGPL-3.0-only

using System.IO;
using System.Text.Json;
using CouchSubs.Core.Dubbing;
using CouchSubs.Shell;

namespace ViceDub.App.Services;

/// <summary>
/// Yerel OmniVoice dublajı. Ses sunucusu uygulamayla gelir (omnivoice\server.py); torch ve modeli VoiceStudio'nun Python
/// ortamından kullanır. Ortamın yeri %LOCALAPPDATA%\CouchSubs-Dublaj\omnivoice.json'da yazar:
/// <c>{"python": "D:\\...\\voicestudio\\.venv\\Scripts\\python.exe", "hfHome": "D:\\...\\hf-cache"}</c>
/// (ya da COUCHSUBS_OMNIVOICE_PYTHON ortam değişkeni). Ortam yoksa motor görünmez.
/// </summary>
internal sealed class LocalDubbingModel(PocketDubbingModel? pocket, LocalTtsConfig config) : ILocalDubbingModel
{
    /// <summary>Yerel motorun bir cümle için beklenen en uzun süresi; aşılırsa satır Pocket'le okunur.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(6);

    public static string CacheDirectory => Path.Combine(AppPaths.Data, "tts-cache", "omnivoice");
    public static string ConfigFile => Path.Combine(AppPaths.Data, "omnivoice.json");
    public static string Script => Path.Combine(AppContext.BaseDirectory, "omnivoice", "server.py");

    public int Steps { get; set; } = 16;
    public bool IsInstalled => File.Exists(config.Python) && File.Exists(config.Script);
    public long DownloadBytes => 0;
    public Task DownloadAsync(IProgress<double> progress, CancellationToken cancellationToken) => Task.CompletedTask;
    public byte[] VoiceFile(DubbingVoice voice) => pocket is { IsInstalled: true } local ? local.VoiceFile(voice) : [];

    public ISpeechSynthesizer CreateSynthesizer() =>
        new CachedSpeechSynthesizer(new OmniVoiceBackend(config, () => Steps), CacheDirectory,
            () => pocket is { IsInstalled: true } local ? local.CreateSynthesizer() : null, Timeout, fallbackOnTimeout: false);

    /// <summary>Bu bilgisayarda yerel motor kurulu mu: Python ortamı ve ses sunucusu yerinde mi.</summary>
    public static LocalTtsConfig? FindConfig()
    {
        string? python = Environment.GetEnvironmentVariable("COUCHSUBS_OMNIVOICE_PYTHON");
        string? hfHome = Environment.GetEnvironmentVariable("COUCHSUBS_OMNIVOICE_HF_HOME");
        try
        {
            if (File.Exists(ConfigFile))
            {
                using var json = JsonDocument.Parse(File.ReadAllText(ConfigFile));
                if (python is null && json.RootElement.TryGetProperty("python", out var p)) python = p.GetString();
                if (hfHome is null && json.RootElement.TryGetProperty("hfHome", out var h)) hfHome = h.GetString();
            }
        }
        catch (Exception error) when (error is JsonException or IOException or InvalidOperationException) { }
        if (string.IsNullOrWhiteSpace(python) || !File.Exists(python) || !File.Exists(Script)) return null;
        return new LocalTtsConfig(python, Script, Path.Combine(AppPaths.Data, "omnivoice-voices"), hfHome);
    }
}
