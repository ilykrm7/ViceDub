// SPDX-License-Identifier: AGPL-3.0-only

using System.IO;
using System.Text.Json;
using CouchSubs.Core.Dubbing;
using CouchSubs.Shell;

namespace ViceDub.App.Services;

/// <summary>
/// Yerel OmniVoice dublajı. Ses sunucusu uygulamayla gelir (omnivoice\server.py); Python ortamı ve model ilk kullanımda
/// <see cref="VoiceEngineInstaller"/> ile kurulur ("indir" düğmesi). Ortamın yeri veri klasöründeki omnivoice.json'da yazar:
/// <c>{"python": "...\\venv\\Scripts\\python.exe", "hfHome": "...\\hf"}</c> (ya da COUCHSUBS_OMNIVOICE_PYTHON ortam değişkeni;
/// VoiceStudio'nun ortamı da gösterilebilir).
/// </summary>
internal sealed class LocalDubbingModel(PocketDubbingModel? pocket, LocalTtsConfig? found) : ILocalDubbingModel
{
    /// <summary>Yerel motorun bir cümle için beklenen en uzun süresi; aşılırsa satır Pocket'le okunur.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(6);

    private LocalTtsConfig? config = found;

    public static string CacheDirectory => Path.Combine(AppPaths.Data, "tts-cache", "omnivoice");
    public static string ConfigFile => Path.Combine(AppPaths.Data, "omnivoice.json");
    public static string Script => Path.Combine(AppContext.BaseDirectory, "omnivoice", "server.py");
    public static string VoicesDirectory => Path.Combine(AppPaths.Data, "omnivoice-voices");
    /// <summary>Uygulamayla gelen, önceden tasarlanmış seslerin örnek kayıtları: herkes aynı Jason'ı, aynı Lucia'yı duyar.</summary>
    private static string BundledVoices => Path.Combine(AppContext.BaseDirectory, "omnivoice", "voices");

    public int Steps { get; set; } = 16;
    public bool IsInstalled => config is { } c && File.Exists(c.Python) && File.Exists(c.Script);
    public long DownloadBytes => IsInstalled ? 0 : VoiceEngineInstaller.DownloadBytes;
    public byte[] VoiceFile(DubbingVoice voice) => pocket is { IsInstalled: true } local ? local.VoiceFile(voice) : [];

    public async Task DownloadAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        if (IsInstalled) return;
        await VoiceEngineInstaller.InstallAsync(ConfigFile, progress, cancellationToken);
        config = FindConfig() ?? throw new IOException("Ses motoru kuruldu ama ayarı okunamadı: " + ConfigFile);
    }

    public ISpeechSynthesizer CreateSynthesizer()
    {
        var installed = config ?? throw new InvalidOperationException("Yerel ses motoru kurulu değil.");
        return new CachedSpeechSynthesizer(new OmniVoiceBackend(installed, () => Steps), CacheDirectory,
            () => pocket is { IsInstalled: true } local ? local.CreateSynthesizer() : null, Timeout, fallbackOnTimeout: false);
    }

    /// <summary>
    /// Ses motorunun PyTorch kitaplık klasörü (venv\Lib\site-packages\torch\lib): çeviri motoru aynı CUDA dosyalarını
    /// buradan paylaşır. Motor kurulu değilse null.
    /// </summary>
    public static string? TorchLibrary()
    {
        if (FindConfig() is not { } found || Path.GetDirectoryName(Path.GetDirectoryName(found.Python)) is not { } venv) return null;
        var library = Path.Combine(venv, "Lib", "site-packages", "torch", "lib");
        return Directory.Exists(library) ? library : null;
    }

    /// <summary>Bu bilgisayarda yerel motor kurulu mu: Python ortamı ve ses sunucusu yerinde mi. Değilse null.</summary>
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
        CopyBundledVoices();
        return new LocalTtsConfig(python, Script, VoicesDirectory, hfHome);
    }

    /// <summary>Uygulamayla gelen ses kayıtlarını veri klasörüne koyar; orada olanlara (kullanıcının seçtiklerine) dokunmaz.</summary>
    private static void CopyBundledVoices()
    {
        try
        {
            if (!Directory.Exists(BundledVoices)) return;
            Directory.CreateDirectory(VoicesDirectory);
            foreach (var file in Directory.EnumerateFiles(BundledVoices, "*.wav"))
            {
                var target = Path.Combine(VoicesDirectory, Path.GetFileName(file));
                if (!File.Exists(target)) File.Copy(file, target);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
