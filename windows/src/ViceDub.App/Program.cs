// SPDX-License-Identifier: AGPL-3.0-only

using Velopack;

namespace ViceDub.App;

public static class Program
{
    /// <summary>
    /// Velopack kurulum, güncelleme ve kaldırma sırasında uygulamayı kısa süreli çağırır; bu kancalar WPF başlamadan
    /// işlenip çıkılır. Normal açılışta hiçbir şey yapmadan döner.
    /// </summary>
    [STAThread]
    public static void Main(string[] args)
    {
        // İzin yardımcısı ikinci arayüzü/oturumu başlatmaz; kurulum yolu kendi sürecinden alınır.
        if (args.Length == 1 && args[0] == Services.WindowsFirewall.ConfigureArgument)
        {
            Environment.ExitCode = Services.WindowsFirewall.ConfigureCurrentProcess();
            return;
        }
        // Ses motorunu arayüzsüz kurar (deneme ve sorun giderme): ViceDub.exe --ses-motoru-kur <ilerleme.txt>
        if (args is ["--ses-motoru-kur", var report])
        {
            Environment.ExitCode = InstallVoiceEngine(report);
            return;
        }
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ =>
            {
                Services.WindowsFirewall.RemoveRuleQuietly();
                // ~7 GB'lık yerel ses motoru (Python, PyTorch, model) uygulamayla birlikte gider; ayarlar kalır.
                Services.VoiceEngineInstaller.RemoveQuietly();
            })
            .Run();
        // ViceDub TV'ye yayın yapmaz: altyazı sunucusu (OBS katmanı, dublaj sesi) yalnız bu bilgisayara açık.
        CouchSubs.Core.SubtitleServer.LocalOnly = true;
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    private static int InstallVoiceEngine(string report)
    {
        void Write(string line) => System.IO.File.AppendAllText(report, $"{DateTime.Now:HH:mm:ss} {line}{Environment.NewLine}");
        var gpu = Services.VoiceEngineInstaller.Gpu;
        Write($"ekran kartı: {gpu?.Name ?? "NVIDIA yok"} {gpu?.MemoryMb} MB, kurulabilir: {Services.VoiceEngineInstaller.CanInstall} {Services.VoiceEngineInstaller.Unsupported}, klasör: {Services.VoiceEngineInstaller.Root}");
        var last = -1;
        var progress = new Progress<double>(value =>
        {
            var percent = (int)(value * 100);
            if (percent / 5 == last / 5) return;
            last = percent;
            Write($"%{percent}");
        });
        try
        {
            Services.VoiceEngineInstaller.InstallAsync(Services.LocalDubbingModel.ConfigFile, progress, CancellationToken.None).GetAwaiter().GetResult();
            Write($"tamam: {Services.LocalDubbingModel.ConfigFile}");
            return 0;
        }
        catch (Exception error)
        {
            Write($"hata: {error.Message}");
            return 1;
        }
    }
}
