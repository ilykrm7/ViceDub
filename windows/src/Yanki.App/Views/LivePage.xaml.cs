// SPDX-License-Identifier: AGPL-3.0-only

using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using CouchSubs.Core;
using CouchSubs.Core.Dubbing;
using CouchSubs.Shell;
using Yanki.App.Services;

namespace Yanki.App.Views;

/// <summary>
/// Canlı sayfası: okumayı başlat/durdur, oyun üstü altyazının önizlemesi, konuşma akışı, ses gecikmesi, kadro.
/// Bütün veri denetleyiciden (AppController) ve altyazı günlüğünden (SessionStats) gelir.
/// </summary>
public partial class LivePage : UserControl
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private readonly AppController controller;
    private readonly SessionStats stats;
    private readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private DateTime? sessionStart;

    public LivePage(AppController controller, SessionStats stats)
    {
        this.controller = controller;
        this.stats = stats;
        InitializeComponent();
        BuildEqualizer();
        controller.PropertyChanged += OnChanged;
        stats.Changed += OnStats;
        clock.Tick += (_, _) => ShowClock();
        Loaded += (_, _) => clock.Start();
        Unloaded += (_, _) => clock.Stop();
        if (controller.IsRunning) sessionStart = DateTime.Now;
        ShowStatus();
        ShowLine();
        ShowFeed();
        ShowStats();
        ShowCast();
        ShowLayers();
        ShowClock();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(AppController.IsRunning):
                sessionStart = controller.IsRunning ? DateTime.Now : null;
                ShowStatus();
                ShowLayers();
                ShowFeed();
                break;
            case nameof(AppController.Ps5StatusText) or nameof(AppController.Ps5Tone) or nameof(AppController.SessionState)
                or nameof(AppController.CanStart) or nameof(AppController.IsStarting):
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
                break;
            case nameof(AppController.PlayedGame):
                ShowStatus();
                break;
        }
    }

    private void OnStats()
    {
        ShowStats();
        ShowFeed();
    }

    // ---- Başlık ve durum ----

    private void ShowStatus()
    {
        var running = controller.IsRunning;
        GameTitle.Text = $"{controller.PlayedGame ?? "GTA 6"} · Türkçe altyazı ve dublaj";
        SourceText.Text = controller.Settings.FrameSource switch
        {
            FrameSource.RemotePlayWindow => "PS5 Remote Play penceresinden okunuyor",
            FrameSource.CaptureWindow => "Seçilen pencereden okunuyor",
            _ => "PS5'e doğrudan bağlanarak okunuyor",
        };
        StatusText.Text = controller.Ps5StatusText;
        var color = controller.Ps5Tone switch
        {
            StatusTone.Good => Color.FromRgb(0x33, 0xDC, 0xCB),
            StatusTone.Warning => Color.FromRgb(0xFF, 0x95, 0x48),
            _ => Color.FromRgb(0x6C, 0x61, 0x86),
        };
        Led.Fill = new SolidColorBrush(color);
        LedGlow.Color = color;
        LedHalo.Fill = new SolidColorBrush(Color.FromArgb(0x26, color.R, color.G, color.B));

        ToggleText.Text = running ? "Durdur" : controller.IsStarting ? "Başlıyor…" : "Başlat";
        ToggleIcon.Data = (Geometry)FindResource(running ? "IconStop" : "IconPlay");
        ToggleButton.IsEnabled = !controller.IsStarting && (running || controller.CanStart);

        PauseButton.IsEnabled = running;
        PauseText.Text = controller.SubtitlesPaused ? "Sürdür" : "Duraklat";
        PauseIcon.Data = (Geometry)FindResource(controller.SubtitlesPaused ? "IconPlay" : "IconPause");
        PauseIcon.Filled = controller.SubtitlesPaused;
        var key = HotkeyTable.KeysFor(controller.Settings.Hotkeys, HotkeyAction.PauseSubtitles).FirstOrDefault();
        PauseKey.Visibility = key is null ? Visibility.Collapsed : Visibility.Visible;
        PauseKeyText.Text = key?.Label ?? "";

        LiveTag.Text = Controls.Track.Spaced(running ? (controller.SubtitlesPaused ? "Duraklatıldı" : "Canlı önizleme") : "Önizleme");
        LiveDot.Visibility = running && !controller.SubtitlesPaused ? Visibility.Visible : Visibility.Collapsed;
        if (controller.LastFrame is { } frame) FrameTag.Text = $"{frame.Width}×{frame.Height} · Remote Play";

        var settings = controller.Settings;
        var engine = settings.OnlineTranslation ? settings.OnlineEngine.DisplayName() : "opus-mt";
        var voice = controller.UsesLocalDubbing ? "OmniVoice · ekran kartı" : controller.UsesGoogleDubbing ? "Google Chirp" : "Pocket";
        EngineMeta.Inlines.Clear();
        EngineMeta.Inlines.Add(new Run("Çeviri "));
        EngineMeta.Inlines.Add(new Run(engine) { Foreground = (Brush)FindResource("YMuted") });
        EngineMeta.Inlines.Add(new Run(" · Ses "));
        EngineMeta.Inlines.Add(new Run(voice) { Foreground = (Brush)FindResource("YMuted") });
    }

    private void ShowClock()
    {
        ClockText.Text = sessionStart is { } start ? "· " + (DateTime.Now - start).ToString(@"hh\:mm\:ss") : "";
        PhoneClock.Text = DateTime.Now.ToString("HH:mm");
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

    private void OnPause(object sender, RoutedEventArgs e) => controller.ToggleSubtitles();

    // ---- Katmanlar ----

    private void ShowLayers()
    {
        var settings = controller.Settings;
        LayerSubtitles.IsEnabled = controller.IsRunning;
        LayerSubtitles.IsChecked = !controller.SubtitlesPaused;
        LayerDubbing.IsChecked = settings.Dubbing.Enabled;
        LayerPrompts.IsChecked = !settings.Dubbing.OnlyNamedSpeakers;
    }

    private void OnLayerSubtitles(object sender, RoutedEventArgs e)
    {
        if (controller.IsRunning && (LayerSubtitles.IsChecked == true) == controller.SubtitlesPaused) controller.ToggleSubtitles();
        ShowLayers();
    }

    private void OnLayerDubbing(object sender, RoutedEventArgs e) =>
        controller.Settings = controller.Settings with { Dubbing = controller.Settings.Dubbing with { Enabled = LayerDubbing.IsChecked == true } };

    private void OnLayerPrompts(object sender, RoutedEventArgs e) => controller.SetOnlyNamedSpeakers(LayerPrompts.IsChecked != true);

    private void OnLayerEnglish(object sender, RoutedEventArgs e)
    {
        ShowLine();
        ShowFeed();
    }

    private bool ShowEnglish => LayerEnglish.IsChecked == true;

    // ---- Sahne ----

    private void OnStageSize(object sender, SizeChangedEventArgs e) =>
        Stage.Clip = new RectangleGeometry(new Rect(e.NewSize), 14, 14);

    private void BuildEqualizer()
    {
        foreach (var height in new[] { 6.0, 13, 9, 14, 7, 11 })
            Equalizer.Children.Add(new Rectangle { Width = 3, Height = height, RadiusX = 1.5, RadiusY = 1.5, Margin = new Thickness(1.5, 0, 1.5, 0),
                VerticalAlignment = VerticalAlignment.Bottom, Fill = (Brush)FindResource("YLucia") });
    }

    private void ShowLine()
    {
        var translation = DemoLines is { Count: > 0 } demo ? demo[^1].Translation : controller.LastTranslation;
        SubtitleLine.Inlines.Clear();
        if (string.IsNullOrWhiteSpace(translation))
        {
            SubtitleLine.Inlines.Add(new Run("Oyunda konuşma başlayınca altyazı burada da görünür.") { Foreground = (Brush)FindResource("YMuted"), FontWeight = FontWeights.Normal, FontSize = 17 });
            SubtitleEnglish.Visibility = Visibility.Collapsed;
            return;
        }
        var (speaker, body) = Split(translation);
        var brush = SpeakerBrush(speaker);
        if (speaker is not null) SubtitleLine.Inlines.Add(new Run(Title(speaker) + ": ") { Foreground = brush, FontWeight = FontWeights.Bold });
        SubtitleLine.Inlines.Add(new Run(body));
        SubtitleEnglish.Text = Split(DemoLines is { Count: > 0 } lines ? lines[^1].Source : controller.LastSource).Body;
        SubtitleEnglish.Visibility = ShowEnglish && SubtitleEnglish.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var bar in Equalizer.Children.OfType<Rectangle>()) bar.Fill = brush;
    }

    // ---- Konuşma akışı ----

    /// <summary>Ekran görüntüsü aracı (--render-yanki) için örnek konuşma (İngilizce, Türkçe); gerçek kullanımda null.</summary>
    internal static IReadOnlyList<(string Source, string Translation)>? DemoLines { get; set; }

    private IReadOnlyList<SubtitleHistory.Entry> Recent() => DemoLines is { } demo
        ? [.. demo.Select((line, i) => new SubtitleHistory.Entry(i, DateTime.UtcNow.AddSeconds(i * 4 - 40), line.Source, line.Translation, LineOrigin.Engine)).Reverse()]
        : controller.History;

    private void ShowFeed()
    {
        var entries = Recent().Take(7).Reverse().ToList();
        var since = sessionStart?.ToUniversalTime();
        var session = since is null ? 0 : controller.History.Count(entry => entry.Date >= since);
        FeedCount.Text = since is null ? $"son {entries.Count}" : $"{session} replik · son {entries.Count}";
        FeedEmpty.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        FeedList.ItemsSource = entries.Select((entry, index) =>
        {
            var (speaker, turkish) = Split(entry.Translation);
            var english = Split(entry.Source).Body;
            var dub = stats.DubbingTimeFor(turkish);
            var now = index == entries.Count - 1 && (DemoLines is not null || controller.IsRunning && entry.Translation == controller.LastTranslation);
            var origin = entry.Origin == LineOrigin.Pack ? "paket" : null;
            return new FeedItem(entry.Date.ToLocalTime().ToString("HH:mm:ss"), speaker is null ? "—" : speaker.ToUpperInvariant(), SpeakerBrush(speaker),
                turkish, english, ShowEnglish && english.Length > 0, now, origin, dub is { } ms ? $"{ms / 1000.0:0.0} sn".Replace('.', ',') : null);
        }).ToList();
    }

    public sealed record FeedItem(string Time, string Speaker, Brush SpeakerBrush, string Turkish, string English, bool HasEnglish, bool IsNow,
                                  string? Origin, string? Dub)
    {
        public Visibility EnglishVisibility => HasEnglish ? Visibility.Visible : Visibility.Collapsed;
        public Visibility NowVisibility => IsNow ? Visibility.Visible : Visibility.Collapsed;
        public Visibility OriginVisibility => Origin is null ? Visibility.Collapsed : Visibility.Visible;
        public Visibility DubVisibility => Dub is null ? Visibility.Collapsed : Visibility.Visible;
    }

    // ---- Sayılar ----

    private void ShowStats()
    {
        var snapshot = stats.Take();
        MedianText.Text = snapshot.MedianMs is { } median ? Seconds(median) : "—";
        MedianNote.Text = snapshot.SlowMs is { } slow ? $"sn ortanca · en yavaş %10: {Seconds(slow)} sn" : "sn ortanca · henüz ses yok";
        Spark.Values = snapshot.Recent;
        SkippedText.Text = snapshot.Skipped.ToString(Turkish);
        RepeatText.Text = snapshot.Repeated.ToString(Turkish);
        TranslateText.Text = snapshot.GeminiMs is { } ms ? Seconds(ms) : "—";
        GeminiCount.Text = $"Gemini {snapshot.GeminiCount}";
        LocalCount.Text = $"yerel {snapshot.LocalCount}";
        var total = snapshot.GeminiCount + snapshot.LocalCount;
        SplitOnline.Width = new GridLength(total == 0 ? 1 : snapshot.GeminiCount, GridUnitType.Star);
        SplitLocal.Width = new GridLength(total == 0 ? 0 : snapshot.LocalCount, GridUnitType.Star);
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
            var color = SpeakerBrush(key);
            return new CastItem(Title(key), key[..1], Capitalize(voice?.Style ?? voiceName), voiceName, voice?.Seed ?? key.Length,
                color, Avatar(((SolidColorBrush)color).Color));
        }).ToList();
        var side = cast.Assignments.Count - mains.Count;
        SideCount.Text = side > 0 ? $"+ {side} yan karakter otomatik seslendiriliyor" : "Yan karakterler ilk konuştuklarında ses alır";
    }

    public sealed record CastItem(string Name, string Initial, string Description, string Voice, int Seed, Brush Color, Brush Avatar);

    private async void OnPreviewVoice(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string voice }) return;
        try { await controller.PreviewNamedVoiceAsync(voice); }
        catch (Exception error) { StartupGuard.Log("Ses dinletilemedi", error); }
    }

    private void OnEditCast(object sender, RoutedEventArgs e) => SettingsWindow.Open(Window.GetWindow(this), controller);

    // ---- Yardımcılar ----

    /// <summary>"Lucia: Alo?" → ("LUCIA"... değil, yazıldığı gibi "Lucia", "Alo?"); satırlar tek satıra iner.</summary>
    private static (string? Speaker, string Body) Split(string text)
    {
        var flat = string.Join(" ", text.Split('\n', '\r').Select(part => part.Trim()).Where(part => part.Length > 0));
        return SpeakerPrefix.Parse(flat) is { } prefix ? (prefix.Name, prefix.Body) : (null, flat);
    }

    private static string Title(string name) =>
        string.Join(" ", name.Split(' ').Select(word => word.Length == 0 ? word : word[..1].ToUpper(Turkish) + word[1..].ToLower(Turkish)));

    private static string Capitalize(string text) => text.Length == 0 ? text : text[..1].ToUpper(Turkish) + text[1..];

    private static readonly Color[] SidePalette =
    [
        Color.FromRgb(0x9A, 0xA7, 0xFF), Color.FromRgb(0x8F, 0xE0, 0xB0), Color.FromRgb(0xFF, 0xA3, 0x8A),
        Color.FromRgb(0xE6, 0xA8, 0xFF), Color.FromRgb(0xFF, 0xD2, 0x7A), Color.FromRgb(0xC9, 0xB3, 0x8F),
    ];

    /// <summary>Ana karakterlerin sabit rengi; ötekiler adlarından türetilen sabit bir renk.</summary>
    private Brush SpeakerBrush(string? speaker)
    {
        switch (speaker?.ToUpper(Turkish))
        {
            case null: return (Brush)FindResource("YMuted");
            case "JASON": return (Brush)FindResource("YJason");
            case "LUCIA": return (Brush)FindResource("YLucia");
            case "CAL": return (Brush)FindResource("YCal");
        }
        var hash = speaker.ToUpper(Turkish).Aggregate(17, (sum, c) => sum * 31 + c);
        return new SolidColorBrush(SidePalette[Math.Abs(hash % SidePalette.Length)]);
    }

    private static Brush Avatar(Color color)
    {
        static byte Mix(byte a, byte b, double t) => (byte)(a + (b - a) * t);
        var light = Color.FromRgb(Mix(color.R, 255, 0.35), Mix(color.G, 255, 0.35), Mix(color.B, 255, 0.35));
        var dark = Color.FromRgb(Mix(color.R, 0, 0.15), Mix(color.G, 0, 0.15), Mix(color.B, 0, 0.15));
        return new LinearGradientBrush(light, dark, 50);
    }
}
