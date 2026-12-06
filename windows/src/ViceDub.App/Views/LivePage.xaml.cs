// SPDX-License-Identifier: AGPL-3.0-only

using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ViceDub.Core;
using ViceDub.Core.Dubbing;
using ViceDub.RemotePlay;
using ViceDub.Shell;
using ViceDub.App.Services;

namespace ViceDub.App.Views;

/// <summary>
/// Canlı sayfası: okumayı başlat/durdur, Remote Play'in canlı görüntüsü üstünde son Türkçe satır, son konuşmalar, altyazı ve
/// ses anahtarları, ses motoru kurulu değilse tek tıkla kurulum, ana karakterler. Veri denetleyiciden (AppController) ve
/// altyazı günlüğünden (SessionStats) gelir.
/// </summary>
public partial class LivePage : UserControl
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    /// <summary>Önizleme saniyede bir yenilenir: tam boy kare 8 MB, her kareyi çizmek boşa iş olurdu.</summary>
    private const int PreviewIntervalMs = 1000;
    private readonly AppController controller;
    private readonly SessionStats stats;
    private long lastPreview;

    public LivePage(AppController controller, SessionStats stats)
    {
        this.controller = controller;
        this.stats = stats;
        InitializeComponent();
        controller.PropertyChanged += OnChanged;
        stats.Changed += OnStats;
        IsVisibleChanged += (_, _) => { if (IsVisible) ShowPreview(force: true); };
        ShowStatus();
        ShowLine();
        ShowFeed();
        ShowCast();
        ShowLayers();
        ShowEngine();
        ShowPreview(force: true);
    }

    /// <summary>Kadro sayfasını açar (ViceDub penceresi verir).</summary>
    public Action? OpenCast { get; init; }
    /// <summary>Okuma alanı sayfasını açar.</summary>
    public Action? OpenArea { get; init; }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(AppController.IsRunning):
                ShowStatus();
                ShowLayers();
                ShowFeed();
                ShowPreview(force: true);
                break;
            case nameof(AppController.Ps5StatusText) or nameof(AppController.Ps5Tone) or nameof(AppController.SessionState)
                or nameof(AppController.CanStart) or nameof(AppController.IsStarting) or nameof(AppController.PlayedGame)
                or nameof(AppController.GeminiFallbackText) or nameof(AppController.DialogueHint) or nameof(AppController.OnlineIssue):
                ShowStatus();
                break;
            case nameof(AppController.SubtitlesPaused):
                ShowStatus();
                ShowLayers();
                break;
            case nameof(AppController.LastTranslation) or nameof(AppController.LastSource):
                ShowLine();
                ShowFeed();
                break;
            case nameof(AppController.History):
                ShowFeed();
                break;
            case nameof(AppController.Settings):
                ShowCast();
                ShowLayers();
                ShowStatus();
                ShowEngine();
                break;
            case nameof(AppController.DubbingInstalled) or nameof(AppController.DubbingDownloading) or nameof(AppController.DubbingProgress)
                or nameof(AppController.DubbingProgressDetail) or nameof(AppController.DubbingError) or nameof(AppController.DubbingDownloadBytes):
                ShowEngine();
                break;
            case nameof(AppController.LastFrame):
                ShowPreview(force: false);
                break;
        }
    }

    private void OnStats()
    {
        ShowStatus();
        ShowFeed();
    }

    // ---- Başlık ve durum ----

    private void ShowStatus()
    {
        var running = controller.IsRunning;
        var median = stats.Take().MedianMs;
        var status = FailureStatus(running) ?? controller.Ps5StatusText.TrimEnd('.');
        StatusText.Text = running && median is { } ms
            ? $"{status}. Türkçe ses ortalama {Seconds(ms)} saniyede geliyor."
            : status.Length > 0 ? status + "." : "";
        var quota = running ? controller.GeminiFallbackText : null;
        QuotaBadge.Visibility = string.IsNullOrEmpty(quota) ? Visibility.Collapsed : Visibility.Visible;
        QuotaBadgeText.Text = quota ?? "";
        var hint = running && controller.OnlineIssue == OnlineKeyState.Invalid && controller.Settings.Engine == TranslationEngine.Gemini
            ? "Gemini anahtarı geçersiz: Ayarlar › Çeviri'den anahtarı yeniden yapıştır."
            : running ? controller.DialogueHint : null;
        HintText.Text = hint ?? "";
        HintText.Visibility = string.IsNullOrEmpty(hint) ? Visibility.Collapsed : Visibility.Visible;
        var led = controller.Ps5Tone switch
        {
            StatusTone.Good => Color.FromRgb(0x2E, 0xE6, 0xD6),
            StatusTone.Warning => Color.FromRgb(0xFF, 0xB8, 0x6B),
            _ => Color.FromRgb(0x7E, 0x6F, 0x9C),
        };
        Led.Fill = new SolidColorBrush(led);
        LedGlow.Color = led;

        ToggleText.Text = running ? "Durdur" : controller.IsStarting ? "Başlıyor…" : "Başlat";
        ToggleIcon.Data = (Geometry)FindResource(running ? "IconStop" : "IconPlay");
        ToggleButton.IsEnabled = !controller.IsStarting && (running || controller.CanStart);

        var settings = controller.Settings;
        SourceText.Text = settings.FrameSource switch
        {
            FrameSource.RemotePlayWindow => settings.RemotePlayApp == RemotePlayApp.Chiaki ? "chiaki-ng" : "Remote Play",
            FrameSource.CaptureWindow => "Seçilen pencere",
            _ => "PS5",
        };
        LiveDot.Visibility = running && !controller.SubtitlesPaused ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Sık kurulum hataları: tek cümle Türkçe. Diğer durumlarda null (yerelleştirilmiş durum metni kalır).</summary>
    private string? FailureStatus(bool running)
    {
        if (!running) return null;
        var settings = controller.Settings;
        if (settings.FrameSource == FrameSource.RemotePlayWindow && !controller.RemotePlayMissing
            && controller.SessionState.Phase != SessionPhase.Streaming)
            return "Remote Play penceresi bulunamadı: PS Remote Play ya da chiaki-ng'yi bu bilgisayarda açıp oyunu başlat";
        if (controller.SessionState.Reason?.Kind == DisconnectKind.Network)
            return "PS5'e ulaşılamıyor; VPN açıksa kapat, Remote Play bağlantısını kesiyor olabilir";
        return null;
    }

    private async void OnToggle(object sender, RoutedEventArgs e)
    {
        var starting = !controller.IsRunning;
        try
        {
            if (starting) await controller.StartAsync(); else controller.Stop();
        }
        catch (Exception error)
        {
            StartupGuard.Log(starting ? "Çeviri başlatılamadı" : "Çeviri durdurulamadı", error);
            StartupGuard.Show(Application.Current, StartupGuard.ErrorMessage(error));
        }
    }

    private void OnShowArea(object sender, RoutedEventArgs e) => OpenArea?.Invoke();

    // ---- Anahtarlar ----

    private void ShowLayers()
    {
        var settings = controller.Settings;
        LayerSubtitles.IsEnabled = controller.IsRunning;
        LayerSubtitles.IsChecked = !controller.SubtitlesPaused;
        LayerDubbing.IsChecked = settings.Dubbing.Enabled;
    }

    private void OnLayerSubtitles(object sender, RoutedEventArgs e)
    {
        if (controller.IsRunning && (LayerSubtitles.IsChecked == true) == controller.SubtitlesPaused) controller.ToggleSubtitles();
        ShowLayers();
    }

    private void OnLayerDubbing(object sender, RoutedEventArgs e) =>
        controller.Settings = controller.Settings with { Dubbing = controller.Settings.Dubbing with { Enabled = LayerDubbing.IsChecked == true } };

    private void OnLayerEnglish(object sender, RoutedEventArgs e) => ShowFeed();

    private bool ShowEnglish => LayerEnglish.IsChecked == true;

    // ---- Ses motoru ----

    /// <summary>Seçili ses motoru kurulu değilse kart görünür: kurulum, ilerleme ya da hata.</summary>
    private void ShowEngine()
    {
        var needPocket = controller.Settings.Dubbing.Enabled && !controller.DubbingInstalled && controller.DubbingDownloadBytes > 0
            && controller.Settings.Dubbing.Engine != DubbingEngine.Local;
        var offerHq = controller.Settings.Dubbing.Enabled && !needPocket && controller.LocalDubbingAvailable && !controller.LocalVoiceInstalled
            && VoiceEngineInstaller.CanInstall;
        var installingHq = controller.DubbingDownloading && controller.Settings.Dubbing.Engine == DubbingEngine.Local;
        EngineCard.Visibility = offerHq || needPocket || installingHq ? Visibility.Visible : Visibility.Collapsed;
        if (EngineCard.Visibility != Visibility.Visible) return;
        var local = offerHq || installingHq;
        EngineTitle.Text = local ? "Daha doğal ses – isteğe bağlı, ~6,5 GB" : "Türkçe sesler indirilmedi";
        EngineProgress.Visibility = controller.DubbingDownloading ? Visibility.Visible : Visibility.Collapsed;
        EngineProgress.Value = controller.DubbingProgress;
        EngineButton.Visibility = controller.DubbingDownloading ? Visibility.Collapsed : Visibility.Visible;
        if (controller.DubbingDownloading)
        {
            var detail = controller.DubbingProgressDetail is { Length: > 0 } extra ? $" {extra}." : "";
            EngineHint.Text = $"{(local ? "Kuruluyor" : "İniyor")}… %{controller.DubbingProgress * 100:0}.{detail} Bu arada altyazı çalışır; bitince ses kendiliğinden başlar.";
            return;
        }
        var reason = !local && VoiceEngineInstaller.Gpu is not null && VoiceEngineInstaller.Unsupported is { } why ? why + ". " : "";
        EngineHint.Text = controller.DubbingError is { } error
            ? "Olmadı: " + error
            : local
                ? $"İsteğe bağlı. Hafif ses bu arada çalışır. Bir kez iner: ~6,5 GB, diskte ~7 GB ({VoiceEngineInstaller.Gpu?.Name})."
                : $"{reason}Bir kez iner: {controller.DubbingDownloadBytes / 1_000_000:N0} MB.";
        EngineButton.Content = controller.DubbingError is null ? (local ? "İndir" : "İndir") : "Yeniden dene";
    }

    private async void OnInstallEngine(object sender, RoutedEventArgs e)
    {
        if (controller.LocalDubbingAvailable && !controller.LocalVoiceInstalled && VoiceEngineInstaller.CanInstall
            && controller.Settings.Dubbing.Engine != DubbingEngine.Local)
            controller.Settings = controller.Settings with { Dubbing = controller.Settings.Dubbing with { Engine = DubbingEngine.Local } };
        try { await controller.DownloadDubbingAsync(); }
        catch (Exception error) { StartupGuard.Log("Ses motoru kurulamadı", error); }
        ShowEngine();
    }

    // ---- Görüntü ----

    /// <summary>Ekran görüntüsü aracı için örnek kare (VICEDUB_DEMO_FRAME); gerçek kullanımda null.</summary>
    internal static BitmapSource? DemoFrame { get; set; }

    private void OnLeftSize(object sender, SizeChangedEventArgs e)
    {
        // Görüntü 16:9; listeye en az ~150 px kalsın.
        var ideal = LeftColumn.ActualWidth * 9 / 16;
        var room = Math.Max(160, LeftColumn.ActualHeight - 56 - 150);
        Stage.Height = Math.Min(ideal, room);
    }

    private void OnStageSize(object sender, SizeChangedEventArgs e) =>
        Stage.Clip = new RectangleGeometry(new Rect(e.NewSize), 8, 8);

    private void ShowPreview(bool force)
    {
        if (DemoFrame is { } demo)
        {
            Preview.Source = demo;
            PreviewEmpty.Visibility = Visibility.Collapsed;
            return;
        }
        if (!IsVisible && !force) return;
        var now = Environment.TickCount64;
        if (!force && now - lastPreview < PreviewIntervalMs) return;
        lastPreview = now;
        if (!controller.IsRunning || controller.LastFrame is not { Width: > 0, Height: > 0 } frame)
        {
            Preview.Source = null;
            PreviewEmpty.Visibility = Visibility.Visible;
            return;
        }
        var bitmap = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null, frame.Pixels, frame.Stride);
        bitmap.Freeze();
        Preview.Source = bitmap;
        PreviewEmpty.Visibility = Visibility.Collapsed;
    }

    private void ShowLine()
    {
        var translation = DemoLines is { Count: > 0 } demo ? demo[^1].Translation : controller.LastTranslation;
        SubtitleLine.Inlines.Clear();
        if (string.IsNullOrWhiteSpace(translation)) return;
        var (speaker, body) = Split(translation);
        if (speaker is not null) SubtitleLine.Inlines.Add(new Run(Title(speaker) + ": ") { Foreground = SpeakerBrush(speaker) });
        SubtitleLine.Inlines.Add(new Run(body));
    }

    // ---- Son konuşmalar ----

    /// <summary>Ekran görüntüsü aracı (--render-vicedub) için örnek konuşma (İngilizce, Türkçe); gerçek kullanımda null.</summary>
    internal static IReadOnlyList<(string Source, string Translation)>? DemoLines { get; set; }

    private IReadOnlyList<SubtitleHistory.Entry> Recent() => DemoLines is { } demo
        ? [.. demo.Select((line, i) => new SubtitleHistory.Entry(i, DateTime.UtcNow.AddSeconds(i * 4 - 40), line.Source, line.Translation, LineOrigin.Engine)).Reverse()]
        : controller.History;

    private void ShowFeed()
    {
        // En yeni üstte: listeye bakınca son söylenen hemen görünür.
        var entries = Recent().Take(30).ToList();
        FeedEmpty.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        FeedList.ItemsSource = entries.Select(entry =>
        {
            var (speaker, turkish) = Split(entry.Translation);
            var english = Split(entry.Source).Body;
            var dub = stats.DubbingTimeFor(turkish);
            return new FeedItem(entry.Date.ToLocalTime().ToString("HH:mm:ss"), speaker is null ? "" : Title(speaker), SpeakerBrush(speaker),
                turkish, english, ShowEnglish && english.Length > 0, dub is { } ms ? $"{Seconds(ms)} sn" : null);
        }).ToList();
    }

    public sealed record FeedItem(string Time, string Speaker, Brush SpeakerBrush, string Turkish, string English, bool HasEnglish, string? Dub)
    {
        public Visibility EnglishVisibility => HasEnglish ? Visibility.Visible : Visibility.Collapsed;
        public Visibility DubVisibility => Dub is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private static string Seconds(int milliseconds) => (milliseconds / 1000.0).ToString("0.0", Turkish);

    // ---- Kadro ----

    private void ShowCast()
    {
        var cast = controller.Settings.Dubbing.LocalCast;
        var mains = cast.MainCharacterKeys.Where(cast.Assignments.ContainsKey).ToList();
        CastList.ItemsSource = mains.Select(key =>
        {
            var voiceName = cast.Assignments[key];
            var voice = OmniVoices.Find(voiceName);
            return new CastItem(Title(key), key[..1], Capitalize(voice?.Style ?? voiceName), voiceName, SpeakerBrush(key));
        }).ToList();
        var side = cast.Assignments.Count - mains.Count;
        SideCount.Content = side > 0 ? $"{side} yan karakteri düzenle" : "Kadroyu aç";
    }

    public sealed record CastItem(string Name, string Initial, string Description, string Voice, Brush Color);

    private async void OnPreviewVoice(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string voice }) return;
        try { await controller.PreviewNamedVoiceAsync(voice); }
        catch (Exception error) { StartupGuard.Log("Ses dinletilemedi", error); }
    }

    private void OnEditCast(object sender, RoutedEventArgs e) => OpenCast?.Invoke();

    // ---- Yardımcılar ----

    /// <summary>"Lucia: Alo?" → ("Lucia", "Alo?"); satırlar tek satıra iner.</summary>
    private static (string? Speaker, string Body) Split(string text)
    {
        var flat = string.Join(" ", text.Split('\n', '\r').Select(part => part.Trim()).Where(part => part.Length > 0));
        return SpeakerPrefix.Parse(flat) is { } prefix ? (prefix.Name, prefix.Body) : (null, flat);
    }

    private static string Title(string name) =>
        string.Join(" ", name.Split(' ').Select(word => word.Length == 0 ? word : word[..1].ToUpper(Turkish) + word[1..].ToLower(Turkish)));

    private static string Capitalize(string text) => text.Length == 0 ? text : text[..1].ToUpper(Turkish) + text[1..];

    private static Brush SpeakerBrush(string? speaker) => speaker is null ? (Brush)Application.Current.FindResource("YMuted") : Controls.SpeakerColors.Brush(speaker);
}
