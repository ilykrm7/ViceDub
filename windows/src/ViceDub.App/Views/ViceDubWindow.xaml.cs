// SPDX-License-Identifier: AGPL-3.0-only

using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using CouchSubs.Core;
using CouchSubs.Shell;
using Microsoft.Win32;
using ViceDub.App.Services;

namespace ViceDub.App.Views;

/// <summary>
/// ViceDub'ın ana penceresi: kendi başlık çubuğu, sol ray ve sayfalar (Canlı; ötekiler şimdilik eski ayar pencerelerini
/// açar). Kurulum bitmediyse sihirbaz gösterilir. Kısayollar, oyun üstü altyazı ve uyanınca yeniden bağlanma eski
/// pencerede olduğu gibidir.
/// </summary>
public partial class ViceDubWindow : Window
{
    private readonly AppController controller;
    private readonly SessionStats stats;
    private GlobalHotkeys? hotkeys;
    private bool showingMain;
    private LivePage? live;

    /// <summary>Ekran görüntüsü aracı (--render-vicedub) için örnek günlük satırları.</summary>
    internal static List<string> DemoStatLines { get; } = [];

    public ViceDubWindow(AppController controller)
    {
        this.controller = controller;
        stats = new SessionStats(action => Dispatcher.BeginInvoke(action));
        foreach (var line in DemoStatLines) stats.OnLine(line);
        InitializeComponent();
        PlaceOnScreen();
        SizeChanged += (_, _) => FitContent();
        Closing += (_, _) => WindowPlacement.Save(this);
        controller.PropertyChanged += OnChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SourceInitialized += (_, _) =>
        {
            hotkeys = new GlobalHotkeys(new WindowInteropHelper(this).Handle, OnHotkey);
            ApplyHotkeys();
        };
        StateChanged += (_, _) => Frame.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
        controller.PcResultReady += PcResultWindow.Display;
        SubtitleOverlayWindow? overlay = null;
        try
        {
            overlay = SubtitleOverlayWindow.Attach(controller);
        }
        catch (Exception error)
        {
            StartupGuard.Log("Altyazı penceresi kurulamadı", error);
            StartupGuard.Show(Application.Current, StartupGuard.OverlayFailedMessage(error));
        }
        Closed += (_, _) =>
        {
            controller.PcResultReady -= PcResultWindow.Display;
            overlay?.Detach();
            hotkeys?.Dispose();
            stats.Dispose();
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            controller.Dispose();
        };
        ShowScreen(force: true);
        ShowStatus();
        ShowUpdate();
        Loaded += async (_, _) =>
        {
            try { await controller.CheckForUpdateAsync(); }
            catch (Exception error) { StartupGuard.Log("Güncelleme denetlenemedi", error); }
        };
        // "ViceDub.exe --baslat": açılır açılmaz okumayı başlatır (kısayoldan ya da uzaktan açınca düğmeye basmak gerekmez).
        if (Environment.GetCommandLineArgs().Contains("--baslat", StringComparer.OrdinalIgnoreCase))
            Loaded += async (_, _) =>
            {
                if (controller.Step != OnboardingStep.Done || controller.IsRunning || !controller.CanStart) return;
                try { await controller.StartAsync(); }
                catch (Exception error) { StartupGuard.Log("Okuma açılışta başlatılamadı", error); }
            };
    }

    /// <summary>Tasarımın sığdığı en küçük alan; pencere bundan küçükse içerik orantılı küçülür, taşmaz.</summary>
    internal const double DesignWidth = 1180, DesignHeight = 760;

    /// <summary>
    /// Son bırakılan yer ve boyut (ekranlardan biri hâlâ varsa); yoksa ekranın çalışma alanının %88'i, en çok 1440×900,
    /// ortada. Eskiden 1440×900 sabitti: laptop ekranını (1536×816) baştan kaplıyordu.
    /// </summary>
    private void PlaceOnScreen()
    {
        if (WindowPlacement.Load() is { } saved)
        {
            (Left, Top, Width, Height) = (saved.Left, saved.Top, saved.Width, saved.Height);
            if (saved.Maximized) WindowState = WindowState.Maximized;
            return;
        }
        var area = SystemParameters.WorkArea;
        Width = Math.Max(MinWidth, Math.Min(1440, Math.Round(area.Width * 0.88)));
        Height = Math.Max(MinHeight, Math.Min(900, Math.Round(area.Height * 0.88)));
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + (area.Height - Height) / 2;
    }

    private void FitContent()
    {
        var size = Frame.Margin.Left > 0 ? new Size(ActualWidth - 14, ActualHeight - 14) : new Size(ActualWidth, ActualHeight);
        var scale = Math.Min(1, Math.Min(size.Width / DesignWidth, size.Height / DesignHeight));
        Frame.LayoutTransform = scale >= 0.999 ? Transform.Identity : new ScaleTransform(scale, scale);
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppController.Step)) ShowScreen();
        if (e.PropertyName is nameof(AppController.IsRunning) or nameof(AppController.HotkeysPaused) or nameof(AppController.Settings))
            ApplyHotkeys();
        if (e.PropertyName is nameof(AppController.Settings) or nameof(AppController.IsRunning)) ShowStatus();
        if (e.PropertyName is nameof(AppController.UpdateVersion) or nameof(AppController.Updating)
            or nameof(AppController.UpdateProgress) or nameof(AppController.UpdateError))
            ShowUpdate();
    }

    private void ShowUpdate()
    {
        var version = controller.UpdateVersion;
        UpdateBar.Visibility = version is null && controller.UpdateError is null ? Visibility.Collapsed : Visibility.Visible;
        if (UpdateBar.Visibility != Visibility.Visible) return;
        var label = version is null ? "" : (version.StartsWith('v') ? version : "v" + version);
        UpdateText.Text = controller.Updating
            ? $"Yeni sürüm iniyor… %{controller.UpdateProgress * 100:0}"
            : controller.UpdateError is { } error
                ? error
                : $"Yeni sürüm var: {label} — Şimdi güncelle / Sonra";
        UpdateNow.IsEnabled = !controller.Updating && version is not null;
        UpdateLater.IsEnabled = !controller.Updating;
    }

    private void OnUpdateLater(object sender, RoutedEventArgs e) => controller.DismissUpdate();

    private async void OnUpdateNow(object sender, RoutedEventArgs e)
    {
        try
        {
            await controller.InstallUpdateAsync();
            if (controller.UpdateLaunched) Close();
        }
        catch (Exception error)
        {
            StartupGuard.Log("Güncelleme kurulamadı", error);
        }
    }

    private void ApplyHotkeys()
    {
        if (hotkeys is null) return;
        hotkeys.Bindings = HotkeyTable.Resolve(controller.Settings.Hotkeys);
        hotkeys.Enabled = controller.IsRunning && !controller.HotkeysPaused;
    }

    private void OnHotkey(HotkeyAction action)
    {
        switch (action)
        {
            case HotkeyAction.ExtraRegion1: _ = controller.TranslateExtraRegionAsync(1); break;
            case HotkeyAction.ExtraRegion2: _ = controller.TranslateExtraRegionAsync(2); break;
            case HotkeyAction.ExtraRegion3: _ = controller.TranslateExtraRegionAsync(3); break;
            case HotkeyAction.PauseSubtitles: controller.ToggleSubtitles(); break;
            case HotkeyAction.Snapshot: controller.RequestSnapshot(); break;
            case HotkeyAction.FreeArea: FreeAreaWindow.Open(controller); break;
            case HotkeyAction.Screen: _ = controller.TranslateScreenAsync(); break;
            case HotkeyAction.ClickThrough: controller.ToggleClickThrough(); break;
        }
    }

    /// <summary>Gösterilen ekran: Canlı (kurulum bitti), ViceDub kurulumu (ilk açılış) ya da PS5 ikinci hesap yolu (eski sihirbaz).</summary>
    private OnboardingStep? shownStep;

    /// <summary>Kurulum bittiyse Canlı sayfası; ilk adımdaysa ViceDub kurulumu; "gelişmiş" PS5 yolunda eski sihirbaz.</summary>
    private void ShowScreen(bool force = false)
    {
        var main = controller.Step == OnboardingStep.Done;
        var kind = main ? OnboardingStep.Done : controller.Step == OnboardingStep.Welcome ? OnboardingStep.Welcome : OnboardingStep.SecondAccount;
        if (!force && kind == shownStep) return;
        shownStep = kind;
        showingMain = main;
        // Kurulum sürerken menü gizli: sayfalar kurulum bitmeden anlamsız.
        NavItems.Visibility = RailSettings.Visibility = main ? Visibility.Visible : Visibility.Collapsed;
        if (main)
        {
            live ??= new LivePage(controller, stats) { OpenCast = () => RailCast.IsChecked = true, OpenArea = () => RailArea.IsChecked = true };
            Host.Content = live;
            RailLive.IsChecked = true;
        }
        else if (kind == OnboardingStep.Welcome)
        {
            Host.Content = new SetupView(controller);
        }
        else
        {
            Host.Content = new OnboardingView(controller);
        }
    }

    private void ShowStatus()
    {
        var settings = controller.Settings;
        var ocr = PaddleOcrReader.PreferCpu ? "işlemci" : "ekran kartı";
        var translation = settings.OnlineTranslation ? $"{settings.OnlineEngine.DisplayName()} → yedek opus-mt" : "opus-mt (cihazda)";
        var voice = controller.UsesLocalDubbing ? $"OmniVoice {settings.Dubbing.LocalSteps} adım" : controller.UsesGoogleDubbing ? "Google Chirp" : "Pocket";
        StatusLeft.Text = $"yazı tanıma {ocr}    çeviri {translation}    ses {voice}";
        StatusRight.Text = $"veri {DataFolder.Root}";
    }

    private void OnRailLive(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded && live is null) return;
        TitleText.Text = "ViceDub — Canlı";
        ShowScreen(force: true);
    }

    private void OnRailPhone(object sender, RoutedEventArgs e)
    {
        TitleText.Text = "ViceDub — Telefon";
        Host.Content = new PhonePage();
    }

    private void OnRailCast(object sender, RoutedEventArgs e)
    {
        TitleText.Text = "ViceDub — Kadro";
        Host.Content = new CastPage(controller);
    }

    private void OnRailAppearance(object sender, RoutedEventArgs e)
    {
        TitleText.Text = "ViceDub — Altyazı görünümü";
        Host.Content = new SubtitlePage(controller);
    }

    private void OnRailArea(object sender, RoutedEventArgs e)
    {
        TitleText.Text = "ViceDub — Okuma alanı";
        Host.Content = new AreaPage(controller, () => OpenSettings("Shortcuts"));
    }

    private void OnRailHistory(object sender, RoutedEventArgs e)
    {
        TitleText.Text = "ViceDub — Geçmiş";
        Host.Content = new HistoryPage(controller, stats);
    }

    private void OnRailSettings(object sender, RoutedEventArgs e)
    {
        TitleText.Text = "ViceDub — Ayarlar";
        Host.Content = new SettingsPage(controller, stats, () => RailCast.IsChecked = true);
    }

    /// <summary>Ayarlar'ı belli bir bölümde açar (ör. Okuma alanı sayfasındaki "Kısayolları değiştir").</summary>
    internal void OpenSettings(string section)
    {
        RailSettings.IsChecked = true;
        if (Host.Content is SettingsPage page) page.ShowSection(section);
    }

    /// <summary>Raydaki bir sayfayı açar ("ayarlar", "altyazi", "gecmis", "kadro"); ekran görüntüsü aracı da kullanır.</summary>
    internal void Open(string page)
    {
        var rail = page switch { "ayarlar" => RailSettings, "altyazi" => RailAppearance, "alan" => RailArea, "gecmis" => RailHistory, "kadro" => RailCast, _ => RailLive };
        rail.IsChecked = true;
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) Dispatcher.Invoke(controller.SystemResumed);
    }
}

/// <summary>Oyundaki telefon: canlı çeviri için okuma alanı henüz ayarlanmadı.</summary>
public sealed class PhonePage : UserControl
{
    public PhonePage()
    {
        var title = new TextBlock { Text = "Oyundaki telefon", FontFamily = (System.Windows.Media.FontFamily)Application.Current.FindResource("YDisplay"),
            FontWeight = FontWeights.SemiBold, FontSize = 28, Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("YText") };
        var body = new TextBlock
        {
            Text = "Telefon mesajlarının canlı çevirisi için önce telefonun ekrandaki yerini ölçmemiz gerekiyor. Oyunda telefonu açtığında haber ver; "
                 + "okuma alanını telefonun üstüne ayarlayıp mesajları burada ve oyunun üstünde Türkçe göstereceğim.",
            Style = (Style)Application.Current.FindResource("YBody"), Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("YMuted"),
            MaxWidth = 640, Margin = new Thickness(0, 12, 0, 0), FontSize = 15, LineHeight = 22,
        };
        Content = new StackPanel { Margin = new Thickness(28, 24, 28, 24), Children = { title, body } };
    }
}
