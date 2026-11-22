// SPDX-License-Identifier: AGPL-3.0-only

using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using CouchSubs.Core;
using CouchSubs.Shell;
using ViceDub.App.Services;

namespace ViceDub.App.Views;

/// <summary>
/// ViceDub'ın Ayarlar sayfası (taslak b4): solda bölümler, ortada ayarlar, sağda son 10 dakikanın sayıları ve Gemini denemesi.
/// Ayarlar <see cref="AppController.Settings"/>'e hemen yazılır. PS5 bağlantısı, okuma alanı ve kısayollar şimdilik eski
/// ayar penceresinde açılır.
/// </summary>
public partial class SettingsPage : UserControl
{
    private readonly AppController controller;
    private readonly SessionStats stats;
    private readonly Action openCast;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool loading;

    /// <summary>Son Gemini denemesi: sayfa her açıldığında yeniden istek gitmesin (hak dolduysa da boşuna istek olmasın).</summary>
    private static (DateTime At, AiTestResult Result)? lastCheck;

    public SettingsPage(AppController controller, SessionStats stats, Action openCast)
    {
        this.controller = controller;
        this.stats = stats;
        this.openCast = openCast;
        InitializeComponent();
        foreach (var model in AiProvider.Gemini.Models())
        {
            var choice = new RadioButton { Content = Localizer.Current[model.Label], Tag = model.Id, Style = (Style)FindResource("YSeg"), GroupName = "GeminiModel" };
            choice.Click += OnModel;
            ModelChoices.Children.Add(choice);
        }
        DataPath.Text = DataFolder.Root;
        VersionText.Text = $"ViceDub {typeof(SettingsPage).Assembly.GetName().Version?.ToString(3) ?? ""}";
        Load();
        ShowStats();
        timer.Tick += (_, _) => ShowStats();
        waitSave.Tick += (_, _) => SaveWaits();
        Loaded += (_, _) =>
        {
            controller.PropertyChanged += OnControllerChanged;
            timer.Start();
            _ = CheckGeminiAsync(force: false);
            _ = CountCacheAsync();
        };
        Unloaded += (_, _) =>
        {
            controller.PropertyChanged -= OnControllerChanged;
            timer.Stop();
        };
    }

    private void OnControllerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppController.Settings) or nameof(AppController.Ps5StatusText)) Load();
    }

    /// <summary>Denetimleri ayarlardan doldurur; bu sırada değişiklik olayları ayara geri yazmaz.</summary>
    private void Load()
    {
        loading = true;
        try
        {
            var s = controller.Settings;
            EngineGemini.IsChecked = s.Engine == TranslationEngine.Gemini;
            EngineFree.IsChecked = s.Engine == TranslationEngine.Free;
            var other = s.Engine is not (TranslationEngine.Gemini or TranslationEngine.Free);
            OtherCard.BorderBrush = other ? new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0x3E, 0x8E)) : (Brush)FindResource("YLine2");
            OtherTitle.Text = other ? $"Diğer · {s.Engine.DisplayName()}" : "Diğer";
            KeyState.Text = controller.HasKey(TranslationEngine.Gemini) ? "● kaydedildi" : "anahtar yok";
            KeyState.Foreground = (Brush)FindResource(controller.HasKey(TranslationEngine.Gemini) ? "YTeal" : "YOrange");
            foreach (var choice in ModelChoices.Children.OfType<RadioButton>()) choice.IsChecked = (string)choice.Tag == s.GeminiModel;
            if (!Instruction.IsKeyboardFocused) Instruction.Text = s.AiInstruction;
            ShowNames.IsChecked = s.ShowSpeakerNames;
            DeviceCpu.IsChecked = s.TranslationDevice == TranslationDevice.Cpu;
            DeviceGpu.IsChecked = s.TranslationDevice == TranslationDevice.Gpu;
            Packs.IsChecked = s.GamePacks;
            Pool.IsChecked = s.SharePool;
            NavTranslationHint.Text = s.Engine == TranslationEngine.Gemini ? $"Gemini · {Localizer.Current[AiProvider.Gemini.Model(s.GeminiModel).Label]}"
                : s.Engine == TranslationEngine.Free ? "yerel (opus-mt)" : s.Engine.DisplayName();

            var d = s.Dubbing;
            DubbingOn.IsChecked = d.Enabled;
            VoiceLocal.IsChecked = d.Engine == DubbingEngine.Local;
            VoicePocket.IsChecked = d.Engine is DubbingEngine.Natural or DubbingEngine.Fast;
            VoiceGoogle.IsChecked = d.Engine == DubbingEngine.Google;
            Steps8.IsChecked = d.LocalSteps <= 8;
            Steps16.IsChecked = d.LocalSteps is > 8 and <= 16;
            Steps32.IsChecked = d.LocalSteps > 16;
            NamedOnly.IsChecked = d.OnlyNamedSpeakers;
            NavDubbingHint.Text = !d.Enabled ? "kapalı" : d.Engine == DubbingEngine.Local ? $"OmniVoice · {d.LocalSteps} adım" : d.Engine == DubbingEngine.Google ? "Google Chirp" : "Pocket";

            OcrAdvanced.IsChecked = s.OcrEngine == OcrEngine.Advanced;
            OcrWindows.IsChecked = s.OcrEngine == OcrEngine.Windows;
            FastDetect.IsChecked = s.FastSubtitleDetection;
            MisreadWait.Value = s.MisreadWaitMs;
            PartialWait.Value = s.PartialWaitMs;
            MisreadValue.Text = $"{s.MisreadWaitMs} ms";
            PartialValue.Text = $"{s.PartialWaitMs} ms";
            NavOcrHint.Text = $"{(s.OcrEngine == OcrEngine.Advanced ? "Gelişmiş" : "Windows")} · {s.MisreadWaitMs} ms bekleme";

            ConnectionText.Text = (s.FrameSource == FrameSource.RemotePlayWindow ? "Görüntü bu bilgisayardaki PS Remote Play penceresinden okunuyor. " : "Görüntü PS5'e ikinci hesapla bağlanarak alınıyor. ")
                                  + controller.Ps5StatusText;
            NavConnectionHint.Text = s.FrameSource == FrameSource.RemotePlayWindow ? "Remote Play penceresi" : "PS5 ikinci hesap";
        }
        finally
        {
            loading = false;
        }
    }

    private void OnNav(object sender, RoutedEventArgs e)
    {
        if (SectionTranslation is null) return;
        var tag = (string)((FrameworkElement)sender).Tag;
        SectionTranslation.Visibility = tag == "Translation" ? Visibility.Visible : Visibility.Collapsed;
        SectionDubbing.Visibility = tag == "Dubbing" ? Visibility.Visible : Visibility.Collapsed;
        SectionOcr.Visibility = tag == "Ocr" ? Visibility.Visible : Visibility.Collapsed;
        SectionConnection.Visibility = tag == "Connection" ? Visibility.Visible : Visibility.Collapsed;
        SectionGeneral.Visibility = tag == "General" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Change(Func<UserSettings, UserSettings> change)
    {
        if (!loading) controller.Settings = change(controller.Settings);
    }

    // Çeviri ------------------------------------------------------------------------------------------------------------

    private void OnEngine(object sender, RoutedEventArgs e)
    {
        if (loading) return;
        var engine = sender == EngineGemini ? TranslationEngine.Gemini : TranslationEngine.Free;
        if (engine == TranslationEngine.Gemini && !controller.HasKey(TranslationEngine.Gemini))
        {
            ShowStatus(Tone.Warning, "Önce Gemini anahtarını kaydet", "Anahtarı aşağıya yapıştırıp \"Kaydet ve dene\"ye bas. Ücretsiz anahtar: aistudio.google.com", "Anahtar al ↗", "https://aistudio.google.com/apikey");
            Load();
            return;
        }
        Change(s => s.WithEngine(engine));
        if (engine == TranslationEngine.Gemini) _ = CheckGeminiAsync(force: true);
        else StatusCard.Visibility = Visibility.Collapsed;
    }

    private void OnOtherEngines(object sender, RoutedEventArgs e) =>
        SettingsWindow.Open(Window.GetWindow(this), controller, SettingsSection.Translation);

    private void OnModel(object sender, RoutedEventArgs e)
    {
        var id = (string)((FrameworkElement)sender).Tag;
        Change(s => s.WithModel(AiProvider.Gemini, id));
    }

    private void OnInstructionSaved(object sender, RoutedEventArgs e)
    {
        var text = Instruction.Text.Trim();
        if (text != controller.Settings.AiInstruction) Change(s => s with { AiInstruction = text });
    }

    private void OnPreference(object sender, RoutedEventArgs e) => Change(s => s with
    {
        ShowSpeakerNames = ShowNames.IsChecked == true,
        TranslationDevice = DeviceGpu.IsChecked == true ? TranslationDevice.Gpu : TranslationDevice.Cpu,
        GamePacks = Packs.IsChecked == true,
        SharePool = Pool.IsChecked == true,
    });

    private async void OnSaveKey(object sender, RoutedEventArgs e)
    {
        var key = KeyBox.Password.Trim();
        if (key.Length == 0)
        {
            ShowStatus(Tone.Warning, "Anahtar boş", "Google AI Studio'dan aldığın anahtarı kutuya yapıştır.", "Anahtar al ↗", "https://aistudio.google.com/apikey");
            return;
        }
        ShowStatus(Tone.Info, "Anahtar deneniyor…", "Örnek bir satır Gemini'ye gönderiliyor.", null, null);
        var result = await controller.SetAiKeyAsync(AiProvider.Gemini, key);
        KeyBox.Clear();
        lastCheck = (DateTime.UtcNow, result);
        Show(result);
        Load();
    }

    private async void OnTest(object sender, RoutedEventArgs e) => await CheckGeminiAsync(force: true);

    /// <summary>Kayıtlı anahtarla örnek satırı çevirir; sonuç durum kartında ve sağ sütunda görünür.</summary>
    private async Task CheckGeminiAsync(bool force)
    {
        if (!controller.HasKey(TranslationEngine.Gemini)) { if (force) Show(new AiTestResult(OnlineKeyState.Invalid)); return; }
        if (!force && controller.Settings.Engine != TranslationEngine.Gemini) return;
        if (!force && lastCheck is { } recent && DateTime.UtcNow - recent.At < TimeSpan.FromMinutes(5)) { Show(recent.Result); return; }
        TestButton.IsEnabled = false;
        try
        {
            var result = await controller.TestAiKeyAsync(AiProvider.Gemini);
            lastCheck = (DateTime.UtcNow, result);
            Show(result);
        }
        finally
        {
            TestButton.IsEnabled = true;
        }
    }

    private void Show(AiTestResult result)
    {
        SampleBox.Visibility = result.Sample is { Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        SampleText.Text = result.Sample ?? "";
        switch (result.State)
        {
            case OnlineKeyState.Valid:
                ShowStatus(Tone.Good, "Gemini çalışıyor", $"Anahtar geçerli, model {Localizer.Current[AiProvider.Gemini.Model(controller.Settings.GeminiModel).Label]}. Çeviri Gemini'yle yapılıyor.", null, null);
                break;
            case OnlineKeyState.QuotaExceeded:
                ShowStatus(Tone.Warning, "Bugünkü ücretsiz Gemini hakkı bitti",
                    $"O zamana kadar çeviriyi yerel motor yapıyor. Hak {ResetTime()} yenilenir. Faturalandırma açılınca sınır kalkar (aylık maliyet birkaç dolar).",
                    "Faturalandırmayı aç ↗", "https://aistudio.google.com/usage");
                break;
            case OnlineKeyState.Invalid:
                ShowStatus(Tone.Bad, controller.HasKey(TranslationEngine.Gemini) ? "Anahtar geçersiz" : "Gemini anahtarı yok",
                    "Google AI Studio'dan yeni bir anahtar alıp aşağıya yapıştır.", "Anahtar al ↗", "https://aistudio.google.com/apikey");
                break;
            case OnlineKeyState.ModelRejected:
                ShowStatus(Tone.Warning, "Model kabul edilmedi", "Seçili model bu anahtarla kullanılamıyor; başka bir model seç.", null, null);
                break;
            case OnlineKeyState.Busy:
                ShowStatus(Tone.Warning, "Gemini şu an yoğun", "Biraz sonra kendiliğinden düzelir; bu arada yerel çeviri devrede.", null, null);
                break;
            default:
                ShowStatus(Tone.Bad, "Gemini'ye ulaşılamadı", "İnternet bağlantısını kontrol et (VPN kapalı olmalı). Bu arada yerel çeviri devrede.", null, null);
                break;
        }
    }

    /// <summary>Ücretsiz katmanın günlük hakkı Pasifik saatiyle gece yarısı yenilenir; burada yerel saatle gösterilir.</summary>
    internal static string ResetTime(DateTime? utcNow = null)
    {
        var now = utcNow ?? DateTime.UtcNow;
        TimeZoneInfo pacific;
        try { pacific = TimeZoneInfo.FindSystemTimeZoneById("Pacific Standard Time"); }
        catch (TimeZoneNotFoundException) { return "gece yarısı (ABD Pasifik saati)"; }
        var pacificNow = TimeZoneInfo.ConvertTimeFromUtc(now, pacific);
        var reset = TimeZoneInfo.ConvertTimeToUtc(pacificNow.Date.AddDays(1), pacific).ToLocalTime();
        var day = reset.Date == DateTime.Now.Date ? "bugün" : reset.Date == DateTime.Now.Date.AddDays(1) ? "yarın" : reset.ToString("d MMMM");
        return $"{day} {reset:HH:mm}'de";
    }

    private enum Tone { Info, Good, Warning, Bad }

    private string? statusLink;

    private void ShowStatus(Tone tone, string title, string text, string? action, string? link)
    {
        var color = tone switch
        {
            Tone.Good => Color.FromRgb(0x33, 0xDC, 0xCB),
            Tone.Warning => Color.FromRgb(0xFF, 0x95, 0x48),
            Tone.Bad => Color.FromRgb(0xFF, 0x5A, 0x6A),
            _ => Color.FromRgb(0x5C, 0xC2, 0xFF),
        };
        StatusCard.Visibility = Visibility.Visible;
        StatusCard.BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, color.R, color.G, color.B));
        StatusCard.Background = new SolidColorBrush(Color.FromArgb(0x16, color.R, color.G, color.B));
        StatusTitle.Text = title;
        StatusTitle.Foreground = new SolidColorBrush(Color.FromRgb((byte)((color.R + 255) / 2), (byte)((color.G + 255) / 2), (byte)((color.B + 255) / 2)));
        StatusText.Text = text;
        statusLink = link;
        StatusAction.Visibility = action is null ? Visibility.Collapsed : Visibility.Visible;
        StatusAction.Content = action;
    }

    private void OnStatusAction(object sender, RoutedEventArgs e)
    {
        if (statusLink is not null) BrowserLauncher.Open(new Uri(statusLink));
    }

    private async Task CountCacheAsync()
    {
        var folder = Path.Combine(DataFolder.Root, "translations");
        var count = await Task.Run(() =>
        {
            try { return Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.jsonl").Sum(file => File.ReadLines(file).LongCount()) : 0; }
            catch (IOException) { return 0; }
        });
        CacheCount.Text = count.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));
    }

    // Dublaj ------------------------------------------------------------------------------------------------------------

    private void OnDubbing(object sender, RoutedEventArgs e)
    {
        if (loading) return;
        if (sender is RadioButton { Tag: string steps } && int.TryParse(steps, out var n)) { controller.SetLocalSteps(n); return; }
        if (sender == NamedOnly) { controller.SetOnlyNamedSpeakers(NamedOnly.IsChecked == true); return; }
        var engine = VoiceLocal.IsChecked == true ? DubbingEngine.Local : VoiceGoogle.IsChecked == true ? DubbingEngine.Google : DubbingEngine.Natural;
        Change(s => s with { Dubbing = s.Dubbing with { Enabled = DubbingOn.IsChecked == true, Engine = engine } });
    }

    private void OnAdvancedDubbing(object sender, RoutedEventArgs e) => SettingsWindow.Open(Window.GetWindow(this), controller);

    // Yazı tanıma -------------------------------------------------------------------------------------------------------

    private void OnOcr(object sender, RoutedEventArgs e) => Change(s => s with
    {
        OcrEngine = OcrAdvanced.IsChecked == true ? OcrEngine.Advanced : OcrEngine.Windows,
        FastSubtitleDetection = FastDetect.IsChecked == true,
    });

    private void OnWaitChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (MisreadValue is null || PartialValue is null) return;
        var misread = (int)(Math.Round(MisreadWait.Value / 50) * 50);
        var partial = (int)(Math.Round(PartialWait.Value / 50) * 50);
        MisreadValue.Text = $"{misread} ms";
        PartialValue.Text = $"{partial} ms";
        if (loading) return;
        // Sürüklerken her adımda kaydedilmez (her kayıt okuma hattını yeniden kurar); bırakınca bir kez.
        waitSave.Stop();
        waitSave.Start();
    }

    private readonly DispatcherTimer waitSave = new() { Interval = TimeSpan.FromMilliseconds(450) };

    private void SaveWaits()
    {
        waitSave.Stop();
        var misread = (int)(Math.Round(MisreadWait.Value / 50) * 50);
        var partial = (int)(Math.Round(PartialWait.Value / 50) * 50);
        var s = controller.Settings;
        if (s.MisreadWaitMs != misread || s.PartialWaitMs != partial) Change(x => x with { MisreadWaitMs = misread, PartialWaitMs = partial });
    }

    // Diğer -------------------------------------------------------------------------------------------------------------

    private void OnLegacySettings(object sender, RoutedEventArgs e) => SettingsWindow.Open(Window.GetWindow(this), controller);

    private void OnOpenData(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{DataFolder.Root}\"") { UseShellExecute = true }); }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException) { }
    }

    private void OnAbout(object sender, RoutedEventArgs e) => AboutWindow.Open(Window.GetWindow(this));

    private void ShowStats()
    {
        var snapshot = stats.Take();
        GeminiCount.Text = snapshot.GeminiCount.ToString();
        LocalCount.Text = snapshot.LocalCount.ToString();
        var total = snapshot.GeminiCount + snapshot.LocalCount;
        SplitGemini.Width = new GridLength(total == 0 ? 1 : Math.Max(snapshot.GeminiCount, 0.0001), GridUnitType.Star);
        SplitLocal.Width = new GridLength(total == 0 ? 1 : Math.Max(snapshot.LocalCount, 0.0001), GridUnitType.Star);
        SplitBar.Opacity = total == 0 ? 0.3 : 1;
        GeminiMs.Text = snapshot.GeminiMs is { } g ? $"{g / 1000.0:0.00} sn" : "—";
        VoiceMs.Text = snapshot.MedianMs is { } m ? $"{m / 1000.0:0.0} sn" : "—";
        SkippedText.Text = $"{snapshot.Skipped} / {snapshot.Repeated}";
    }
}
