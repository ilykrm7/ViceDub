// SPDX-License-Identifier: AGPL-3.0-only

using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ViceDub.App.Theme;
using ViceDub.App.Views;
using CouchSubs.Core;
using CouchSubs.Core.LgTv;
using CouchSubs.RemotePlay;
using CouchSubs.Shell;

namespace ViceDub.App.Services;

/// <summary>
/// Geliştirme aracı: <c>CouchSubs.exe --render-screens klasör</c> bütün ekranları açık ve koyu temada PNG'ye
/// döker ve kapanır. Ekranların görünümü Windows makinesi olmadan (sürekli tümleştirmede) böyle denetlenir.
/// </summary>
public static class ScreenRenderer
{
    /// <summary>Uygulama penceresinin boyu (tokens.json › size.windowWidth / windowHeight).</summary>
    private static int Width => (int)DesignTokens.Shared.Size["windowWidth"];
    private static int Height => (int)DesignTokens.Shared.Size["windowHeight"];

    public static void Run(Application app, string folder)
    {
        Directory.CreateDirectory(folder);
        // Açılan ilk pencere kendiliğinden ana pencere sayılır; kapanınca uygulama da kapanmasın.
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var log = Path.Combine(folder, "errors.txt");
        // Bir ekranın hatası diğerlerini durdurmasın; hatalar dosyaya yazılır.
        app.DispatcherUnhandledException += (_, e) =>
        {
            File.AppendAllText(log, $"[dispatcher] {e.Exception}\n\n");
            e.Handled = true;
        };
        foreach (var dark in new[] { false, true })
        {
            ThemeManager.Apply(app.Resources, dark);
            var suffix = dark ? "koyu" : "acik";
            foreach (var step in Enum.GetValues<OnboardingStep>().Where(s => s != OnboardingStep.Done))
            {
                var controller = Demo(step);
                Save(() => new OnboardingView(controller), Width, Height, Path.Combine(folder, $"adim-{(int)step + 1}-{step}-{suffix}.png"));
            }
            Save(() => new MainView(Demo(OnboardingStep.Done)), Width, Height, Path.Combine(folder, $"ana-{suffix}.png"));
            // Uygulamanın gerçek penceresi: XAML'ı (simge dahil) açılıştaki gibi yüklenir.
            Save(() => Detach(new ShellWindow(Demo(OnboardingStep.Done))), Width, Height, Path.Combine(folder, $"pencere-{suffix}.png"));
            Save(() => Detach(new SettingsWindow(Demo(OnboardingStep.Done))), 1000, Height, Path.Combine(folder, $"ayarlar-{suffix}.png"));
            Save(() => Detach(new AboutWindow()), 460, 640, Path.Combine(folder, $"hakkinda-{suffix}.png"));
            // Fork: Google Chirp dublaj kartı (motor seçili, anahtar kayıtlı, birkaç karakter atanmış).
            Save(GoogleDubbingDemo, 760, 1250, Path.Combine(folder, $"dublaj-google-{suffix}.png"));
        }
        app.Shutdown();
    }

    /// <summary>
    /// <c>ViceDub.exe --render-vicedub klasör</c>: ViceDub penceresini örnek konuşmalarla PNG'ye döker (oyun açıkken ekrana
    /// dokunmadan tasarımı denetlemek için).
    /// </summary>
    public static void RunViceDub(Application app, string folder)
    {
        Directory.CreateDirectory(folder);
        Theme.ThemeManager.Apply(app.Resources, forceDark: true);
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        app.DispatcherUnhandledException += (_, e) =>
        {
            File.AppendAllText(Path.Combine(folder, "errors.txt"), $"[dispatcher] {e.Exception}\n\n");
            e.Handled = true;
        };
        LivePage.DemoLines =
        [
            ("Lucia: Hello?", "Lucia: Alo?"),
            ("Jason: Uh, hi.", "Jason: Şey, selam."),
            ("Lucia: God, I thought it was Cal's sister again.", "Lucia: Tanrım, yine Cal'ın kız kardeşi sandım."),
            ("Jason: Yeah, it's just me.", "Jason: Evet, sadece benim."),
            ("Lucia: If Cal were a soccer mom, he'd be exactly like her.", "Lucia: Cal bir futbol annesi olsa tıpkı onun gibi olurdu."),
            ("Jason: Look, he's not gonna do anything. He just needs some attention.", "Jason: Bak, hiçbir şey yapmayacak. Sadece biraz ilgiye ihtiyacı var."),
        ];
        // Canlı sayfasının önizlemesi için örnek kare (oyun görüntüsü depoya girmez; yalnız yerel denemede verilir).
        if (Environment.GetEnvironmentVariable("VICEDUB_DEMO_FRAME") is { Length: > 0 } framePath && File.Exists(framePath))
        {
            var image = new System.Windows.Media.Imaging.BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri(Path.GetFullPath(framePath));
            image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            LivePage.DemoFrame = image;
        }
        var cast = new CouchSubs.Core.Dubbing.OmniCast();
        foreach (var (voice, name) in new[] { ("jason", "Jason"), ("lucia", "Lucia"), ("cal", "Cal"), ("erkek-derin", "Brian"), ("erkek-delikanli", "Mattia") })
            cast.Assign(voice, name);
        var settings = new UserSettings
        {
            OnlineTranslation = true,
            FrameSource = FrameSource.RemotePlayWindow,
            Dubbing = new DubbingSettings { Enabled = true, Engine = DubbingEngine.Local, Output = DubbingOutput.Computer, LocalCast = cast },
        };
        // Geçmiş sayfası için bugünkü oyundan örnek replikler (yeniden eskiye).
        var historyFile = Path.Combine(folder, "demo-history.json");
        var demoLines = new (string Source, string Translation, int Seconds)[]
        {
            ("Linda: then let me remind you, I do not rent rooms to junkies.", "Linda: O zaman hatırlatayım, keşlere oda vermem.", 0),
            ("Linda: There's an Eager Beaver in Port Gellhorn.", "Linda: Port Gellhorn'da bir Eager Beaver var.", 5),
            ("Lucia: Listen, do you know where I can get some painkillers?", "Lucia: Baksana, nereden ağrı kesici bulabilirim, biliyor musun?", 10),
            ("Ask around the motel about painkillers for Jason", "Motelde Jason için ağrı kesici sor", 28),
            ("Lucia: I'll ask around.", "Lucia: Etrafa sorarım.", 41),
            ("Jason: You find 'em, I'll take 'em, baby.", "Jason: Sen onları bul, ben alırım, bebeğim.", 44),
            ("Lucia: I gotta get you some painkillers. Real ones.", "Lucia: Sana ağrı kesici almam lazım. Gerçek olanlar.", 65),
            ("Jason: Hey...", "Jason: Hey...", 72),
        };
        var start = DateTime.UtcNow.AddMinutes(-3);
        File.WriteAllText(historyFile, System.Text.Json.JsonSerializer.Serialize(new
        {
            version = 1,
            entries = demoLines.Select((l, i) => new { id = 100 - i, date = start.AddSeconds(-l.Seconds).ToString("yyyy-MM-ddTHH:mm:ssZ"), source = l.Source, translation = l.Translation, origin = "engine" }),
        }));
        var controller = new AppController(new DemoServices { HistoryFile = historyFile }, new DemoStore(true), new DemoSettings(settings), new DemoSleep(), Localizer.Current, action => action());
        controller.Corrections.Set("You find 'em, I'll take 'em, baby.", "Sen bul, ben yutarım bebeğim.");
        foreach (var line in new[]
        {
            "Dublaj: ses hazır 948 ms (lucia) \"Alo?\"", "Dublaj: ses hazır 1705 ms (jason) \"Şey, selam.\"",
            "Dublaj: ses hazır 844 ms (lucia) \"Tanrım, yine Cal'ın kız kardeşi sandım.\"", "Dublaj: ses hazır 948 ms (jason) \"Evet, sadece benim.\"",
            "Dublaj: ses hazır 1114 ms (lucia) \"Cal bir futbol annesi olsa tıpkı onun g…\"", "Dublaj: ses hazır 965 ms (jason) \"Bak, hiçbir şey yapmayacak.\"",
            "Dublaj: ses hazır 2040 ms (jason) \"Sadece biraz ilgiye ihtiyacı var.\"", "Dublaj: ses hazır 870 ms (lucia) \"Peki.\"",
            "#1 çeviri:gemini:gemini-3.5-flash-lite 578 ms, gösterildi", "#2 çeviri:gemini:gemini-3.5-flash-lite 720 ms, gösterildi",
            "#3 çeviri:opus-mt-ct2-p3 32 ms, gösterildi", "Dublaj: az önce okundu, atlandı \"Peki.\"",
        })
            ViceDubWindow.DemoStatLines.Add(line);
        Save(() => Detach(new ViceDubWindow(controller)), 1440, 900, Path.Combine(folder, "vicedub-canli.png"));
        foreach (var (page, file) in new[] { ("ayarlar", "vicedub-ayarlar.png"), ("altyazi", "vicedub-altyazi.png"), ("alan", "vicedub-alan.png"), ("gecmis", "vicedub-gecmis.png"), ("kadro", "vicedub-kadro.png") })
            Save(() =>
            {
                var window = new ViceDubWindow(controller);
                window.Open(page);
                return Detach(window);
            }, 1440, 900, Path.Combine(folder, file));
        // Ayarlar'ın bölümleri (eski ayar penceresinden taşınanlar dahil).
        foreach (var section in new[] { "Dubbing", "Ocr", "Connection", "Shortcuts", "Stream", "General" })
            Save(() =>
            {
                var window = new ViceDubWindow(controller);
                window.OpenSettings(section);
                return Detach(window);
            }, 1440, 900, Path.Combine(folder, $"vicedub-ayarlar-{section.ToLowerInvariant()}.png"));
        Save(() =>
        {
            var window = new ViceDubWindow(controller);
            window.OpenSettings("Translation");
            if (window.Host.Content is SettingsPage page) page.ShowOtherEngines();
            return Detach(window);
        }, 1440, 900, Path.Combine(folder, "vicedub-ayarlar-diger.png"));
        // Tipik dizüstü ekranındaki gerçek boyut (1920×1080 %125, pencere çalışma alanının %88'i).
        Save(() =>
        {
            var window = new ViceDubWindow(controller);
            window.Open("alan");
            return Detach(window);
        }, 1352, 718, Path.Combine(folder, "vicedub-alan-kucuk.png"));
        // ViceDub kurulumunun beş adımı.
        for (var index = 0; index < 5; index++)
        {
            var at = index;
            Save(() =>
            {
                var window = new ViceDubWindow(Demo(OnboardingStep.Welcome));
                if (window.Host.Content is SetupView setup) setup.Step = at;
                return Detach(window);
            }, 1440, 900, Path.Combine(folder, $"vicedub-kurulum-{at + 1}.png"));
        }
        app.Shutdown();
    }

    /// <summary>Pencerenin içeriğini başka bir pencerede çizebilmek için kendi penceresinden ayırır.</summary>
    private static FrameworkElement Detach(Window window)
    {
        var content = (FrameworkElement)window.Content;
        window.Content = null;
        return content;
    }

    private static AppController Demo(OnboardingStep step)
    {
        var controller = new AppController(new DemoServices(), new DemoStore(step == OnboardingStep.Done), new DemoSettings(), new DemoSleep(),
            Localizer.Current, action => action());
        if (step != OnboardingStep.Done) controller.Step = step;
        return controller;
    }

    private static FrameworkElement GoogleDubbingDemo()
    {
        var cast = new CouchSubs.Core.Dubbing.ChirpCast();
        cast.Assign("Fenrir", "Cal");
        cast.Assign("Algenib", "Police");
        var settings = new UserSettings
        {
            Dubbing = new DubbingSettings { Enabled = true, Engine = DubbingEngine.Google, Output = DubbingOutput.Computer, GoogleCast = cast },
        };
        var controller = new AppController(new DemoServices { GoogleDubbing = new DemoDubbing() }, new DemoStore(true), new DemoSettings(settings),
            new DemoSleep(), Localizer.Current, action => action());
        var card = new DubbingCard();
        card.Attach(controller);
        return new System.Windows.Controls.ScrollViewer { Content = card, Padding = new Thickness(16) };
    }

    private sealed class DemoDubbing : IDubbingModel
    {
        public bool IsInstalled => true;
        public long DownloadBytes => 0;
        public Task DownloadAsync(IProgress<double> progress, CancellationToken cancellationToken) => Task.CompletedTask;
        public byte[] VoiceFile(CouchSubs.Core.Dubbing.DubbingVoice voice) => [];
        public ISpeechSynthesizer CreateSynthesizer() => throw new NotSupportedException();
    }

    private static void Save(Func<FrameworkElement> make, int width, int height, string path)
    {
        try
        {
            Render(make(), width, height, path);
        }
        catch (Exception error)
        {
            File.AppendAllText(Path.Combine(Path.GetDirectoryName(path)!, "errors.txt"), $"[{Path.GetFileName(path)}] {error}\n\n");
        }
    }

    private static void Render(FrameworkElement view, int width, int height, string path)
    {
        // Görüntüye pencere zemini de girsin (içerik saydam zemin üzerinde çizilir).
        var root = new System.Windows.Controls.Border { Child = view };
        root.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "windowBackgroundBrush");
        root.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "textPrimaryBrush");
        var window = new Window
        {
            Content = root, Width = width, Height = height, WindowStyle = WindowStyle.None, ShowInTaskbar = false,
            Left = -10000, Top = -10000, ShowActivated = false,
        };
        window.SetResourceReference(Window.BackgroundProperty, "backgroundBrush");
        window.Show();
        window.UpdateLayout();
        // Yükleme sırasında başlayan arama vb. işlerin ekrana yansıması için kısa bekleme.
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);

        var bitmap = new RenderTargetBitmap(width * 2, height * 2, 192, 192, PixelFormats.Pbgra32);
        bitmap.Render((Visual)window.Content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
        window.Close();
    }

    private sealed class DemoServices : IAppServices
    {
        public IDubbingModel? GoogleDubbing { get; init; }
        public string? HistoryFile { get; init; }
        public ITranslationModel Translation { get; } = new DemoTranslation();
        public Task<IReadOnlyList<ConsoleInfo>> DiscoverConsolesAsync() => Task.FromResult<IReadOnlyList<ConsoleInfo>>([new("192.168.1.20", "PS5-123", true)]);
        public Task<byte[]> AccountIdFromRedirectAsync(Uri redirect) => Task.FromResult(new byte[8]);
        public Task<RegisteredConsole> RegisterAsync(string host, byte[] accountId, uint pin) => throw new NotSupportedException();
        public Task<IReadOnlyList<LgTv>> DiscoverTvsAsync() => Task.FromResult<IReadOnlyList<LgTv>>([new("[LG] webOS TV", "192.168.1.30")]);
        public Task<TvPairing> PairTvAsync(LgTv tv, string? key, string server) => throw new NotSupportedException();
        public IStreamSession MakeStream(RegisteredConsole console, byte[] accountId, string? loginPasscode) => throw new NotSupportedException();
        public IKeeper MakeKeeper(LgTv tv, string? key, IReadOnlyDictionary<string, string> parameters, Func<bool> appConnected, Action<LgTv> onMoved,
                                  Action<string> onKey) => throw new NotSupportedException();
        public string? BundledTvAppVersion => null;
        public Task<bool> IsDevModeOnAsync(string host) => Task.FromResult(false);
        public Task<string> FetchDevKeyAsync(string host, string passphrase) => throw new NotSupportedException();
        public Task<string?> InstalledTvAppVersionAsync(string host, string devKey) => throw new NotSupportedException();
        public Task InstallTvAppAsync(string host, string devKey) => throw new NotSupportedException();
        public Task<int?> RenewDevSessionAsync(string host, string devKey) => Task.FromResult<int?>(null);
        public BundledTvApp? BundledApp(TvBrand brand) => null;
        public Task<bool> IsSamsungDevModeOnAsync(string host) => Task.FromResult(false);
        public Task<(string Version, bool Installed)> InstallSamsungAppAsync(string host, BundledTvApp app, Action<TvInstallEvent> onEvent) => throw new NotSupportedException();
        public Task<bool> IsAndroidDebugOnAsync(string host) => Task.FromResult(false);
        public Task<IReadOnlyList<string>> ScanAndroidTvsAsync() => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<string> InstallAndroidAppAsync(string host, BundledTvApp app, Action<TvInstallEvent> onEvent) => throw new NotSupportedException();
        public ITextReader? MakeReader(string language) => null;
    }

    private sealed class DemoTranslation : ITranslationModel
    {
        public bool IsSupported(string source, string target) => source == "en";
        public bool IsInstalled(string source, string target) => true;
        public Task DownloadAsync(string source, string target, IProgress<double> progress, CancellationToken cancellationToken) => Task.CompletedTask;
        public ITextTranslator Create(string source, string target) => throw new NotSupportedException();
    }

    private sealed class DemoStore(bool ready) : IAppStore
    {
        public void Save<T>(string key, T value) { }
        public T? Load<T>(string key) => !ready ? default : key switch
        {
            StoreKeys.AccountId => (T)(object)new byte[8],
            StoreKeys.Console => (T)(object)new RegisteredConsole("192.168.1.20", "PS5-123", new byte[16], new byte[16]),
            StoreKeys.Tv => (T)(object)new LgTv("[LG] webOS TV", "192.168.1.30"),
            StoreKeys.TvKey => (T)(object)"key",
            StoreKeys.GoogleTtsKey => (T)(object)"demo",
            _ => default,
        };
        public void Remove(string key) { }
    }

    private sealed class DemoSettings(UserSettings? settings = null) : ISettingsStore
    {
        public UserSettings Load() => settings ?? new();
        public void Save(UserSettings settings) { }
    }

    private sealed class DemoSleep : ISleepGuard
    {
        public void Begin(bool keepDisplayOn) { }
        public void End() { }
    }
}
