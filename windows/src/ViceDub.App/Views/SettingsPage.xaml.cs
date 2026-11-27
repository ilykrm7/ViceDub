// SPDX-License-Identifier: AGPL-3.0-only

using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using CouchSubs.Core;
using CouchSubs.Shell;
using ViceDub.App.Services;

namespace ViceDub.App.Views;

/// <summary>
/// ViceDub'ın Ayarlar sayfası (taslak b4): solda bölümler, ortada ayarlar, sağda son 10 dakikanın sayıları ve Gemini denemesi.
/// Eski ayar penceresinin bütün bölümleri burada (okuma alanı ayrı sayfada); ayarlar <see cref="AppController.Settings"/>'e
/// hemen yazılır.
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
        foreach (var count in CpuThreadOptions.Available(Environment.ProcessorCount))
        {
            var choice = new RadioButton { Content = count.ToString(), Tag = count, Style = (Style)FindResource("YSeg"), GroupName = "Threads" };
            choice.Click += OnThreads;
            ThreadChoices.Children.Add(choice);
        }
        DataPath.Text = DataFolder.Root;
        VersionText.Text = $"ViceDub {typeof(SettingsPage).Assembly.GetName().Version?.ToString(3) ?? ""}";
        ObsAddress.Text = $"http://localhost:{controller.ServerPort}/obs";
        // Localhost'u kabul etmeyen yayın programları (TikTok LIVE Studio) için aynı adres bilgisayarın ağ adresiyle.
        // Altyazı sunucusu yalnız bu bilgisayara açık: başka bilgisayardan bağlanılamaz.
        if (!CouchSubs.Core.SubtitleServer.LocalOnly && controller.NetworkObsAddress is { } networkObs) NetworkObsAddress.Text = networkObs;
        else NetworkObsPanel.Visibility = Visibility.Collapsed;
        BuildShortcuts();
        Load();
        ShowStats();
        timer.Tick += (_, _) => ShowStats();
        waitSave.Tick += (_, _) => SaveWaits();
        PreviewKeyDown += OnShortcutKey;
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
            StopRecording();
        };
    }

    /// <summary>Bir bölümü açar ("Translation", "Dubbing", "Ocr", "Connection", "Shortcuts", "Stream", "General").</summary>
    public void ShowSection(string section)
    {
        foreach (var nav in new[] { NavTranslation, NavDubbing, NavOcr, NavConnection, NavShortcuts, NavStream, NavGeneral })
            if ((string)nav.Tag == section) nav.IsChecked = true;
    }

    private void OnControllerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppController.Settings) or nameof(AppController.Ps5StatusText)
            or nameof(AppController.DubbingInstalled) or nameof(AppController.DubbingDownloading) or nameof(AppController.DubbingProgress)
            or nameof(AppController.DubbingProgressDetail)
            or nameof(AppController.DubbingError) or nameof(AppController.HasGoogleTtsKey) or nameof(AppController.UsesGoogleDubbing)
            or nameof(AppController.UsesLocalDubbing) or nameof(AppController.AdvancedOcrInstalled) or nameof(AppController.AdvancedOcrDownloading)
            or nameof(AppController.AdvancedOcrProgress) or nameof(AppController.AdvancedOcrError))
            Load();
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
            OnlyDialogue.IsChecked = s.OnlySpeakerLines;
            DeviceCpu.IsChecked = s.TranslationDevice == TranslationDevice.Cpu;
            DeviceGpu.IsChecked = s.TranslationDevice == TranslationDevice.Gpu;
            var threads = CpuThreadOptions.Normalize(s.CpuTranslationThreads, Environment.ProcessorCount);
            foreach (var choice in ThreadChoices.Children.OfType<RadioButton>()) choice.IsChecked = (int)choice.Tag == threads;
            ThreadRow.Visibility = s.TranslationDevice == TranslationDevice.Cpu ? Visibility.Visible : Visibility.Collapsed;
            var crowded = CpuThreadOptions.NearCapacity(threads, Environment.ProcessorCount);
            ThreadHint.Text = crowded ? "Çoğu çekirdeği kullanır, oyunu yavaşlatabilir" : "İşlemcide çeviri için";
            ThreadHint.Foreground = (Brush)FindResource(crowded ? "YOrange" : "YDim");
            NavTranslationHint.Text = s.Engine == TranslationEngine.Gemini ? $"Gemini · {Localizer.Current[AiProvider.Gemini.Model(s.GeminiModel).Label]}"
                : s.Engine == TranslationEngine.Free ? "yerel (opus-mt)" : s.Engine.DisplayName();
            ShowOtherEngine();

            var d = s.Dubbing;
            DubbingOn.IsChecked = d.Enabled;
            VoiceLocal.Visibility = controller.LocalDubbingAvailable ? Visibility.Visible : Visibility.Collapsed;
            VoiceGoogle.Visibility = controller.GoogleDubbingAvailable ? Visibility.Visible : Visibility.Collapsed;
            VoicePocket.Visibility = controller.NaturalDubbingAvailable || controller.FastDubbingAvailable ? Visibility.Visible : Visibility.Collapsed;
            VoiceEngineBox.Visibility = new[] { VoiceLocal, VoiceGoogle, VoicePocket }.Any(v => v.Visibility == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
            // Seçili motor bu bilgisayarda yoksa (ör. yerel motor seçili ama NVIDIA yok) uygulama Pocket'le konuşur; seçim de öyle görünür.
            VoiceLocal.IsChecked = controller.UsesLocalDubbing;
            VoiceGoogle.IsChecked = controller.UsesGoogleDubbing;
            VoicePocket.IsChecked = !controller.UsesLocalDubbing && !controller.UsesGoogleDubbing;
            Steps8.IsChecked = d.LocalSteps <= 8;
            Steps16.IsChecked = d.LocalSteps is > 8 and <= 16;
            Steps32.IsChecked = d.LocalSteps > 16;
            NamedOnly.IsChecked = d.OnlyNamedSpeakers;
            CatchUp.IsChecked = d.CatchUpWithSpeed;
            BatchSpeech.IsChecked = d.BatchSpeech;
            LevelAudio.IsChecked = d.NormalizeLoudness;
            DuckGame.IsChecked = d.DuckGame;
            OutputComputer.IsChecked = d.Output == DubbingOutput.Computer;
            OutputTv.IsChecked = d.Output == DubbingOutput.Tv;
            GooglePanel.Visibility = controller.UsesGoogleDubbing ? Visibility.Visible : Visibility.Collapsed;
            GoogleKeyState.Text = controller.HasGoogleTtsKey ? "● kayıtlı" : "anahtar yok";
            GoogleKeyState.Foreground = (Brush)FindResource(controller.HasGoogleTtsKey ? "YTeal" : "YOrange");
            GoogleRemove.Visibility = controller.HasGoogleTtsKey ? Visibility.Visible : Visibility.Collapsed;
            // Seçili motor kurulu değilse indirme satırı: Pocket sesleri ya da yerel ses motoru (OmniVoice).
            var localMissing = controller.UsesLocalDubbing && !controller.DubbingInstalled;
            var pocketMissing = VoicePocket.IsChecked == true && d.Engine != DubbingEngine.Fast && controller.NaturalDubbingAvailable && !controller.DubbingInstalled;
            PocketDownload.Visibility = localMissing || pocketMissing ? Visibility.Visible : Visibility.Collapsed;
            PocketDownloadButton.IsEnabled = !controller.DubbingDownloading;
            PocketTitle.Text = localMissing ? "Yerel ses motoru kurulu değil" : "Pocket sesleri yüklü değil";
            PocketDownloadButton.Content = localMissing ? "Kur" : "Sesleri indir";
            var gpu = VoiceEngineInstaller.Gpu is { } card ? $" · {card.Name}" : "";
            var detail = controller.DubbingProgressDetail is { Length: > 0 } extra ? $" · {extra}" : "";
            PocketProgress.Text = controller.DubbingDownloading
                ? localMissing ? $"Kuruluyor… %{(int)(controller.DubbingProgress * 100)}{detail}" : $"İniyor… %{(int)(controller.DubbingProgress * 100)}{detail}"
                : localMissing ? $"Bir kez iner (~6,5 GB, diskte ~7 GB, en az 4 GB ekran kartı belleği){gpu}" : "Bir kez iner (440 MB)";
            DubbingError.Text = controller.DubbingError ?? "";
            DubbingError.Visibility = controller.DubbingError is null ? Visibility.Collapsed : Visibility.Visible;
            NavDubbingHint.Text = !d.Enabled ? "kapalı" : d.Engine == DubbingEngine.Local ? $"OmniVoice · {d.LocalSteps} adım" : d.Engine == DubbingEngine.Google ? "Google Chirp" : "Pocket";

            OcrAdvanced.Visibility = controller.AdvancedOcrAvailable ? Visibility.Visible : Visibility.Collapsed;
            OcrAdvanced.IsChecked = s.OcrEngine == OcrEngine.Advanced;
            OcrWindows.IsChecked = s.OcrEngine == OcrEngine.Windows;
            var needsModel = s.OcrEngine == OcrEngine.Advanced && controller.AdvancedOcrAvailable && !controller.AdvancedOcrInstalled;
            OcrDownload.Visibility = needsModel ? Visibility.Visible : Visibility.Collapsed;
            OcrDownloadButton.IsEnabled = !controller.AdvancedOcrDownloading;
            OcrDownloadText.Text = controller.AdvancedOcrDownloading ? $"Model iniyor… %{(int)(controller.AdvancedOcrProgress * 100)}"
                : controller.AdvancedOcrError ?? "Gelişmiş yazı tanıma modeli yüklü değil (31 MB); inene kadar Windows'unki okur.";
            FastDetect.IsChecked = s.FastSubtitleDetection;
            MisreadWait.Value = s.MisreadWaitMs;
            PartialWait.Value = s.PartialWaitMs;
            MisreadValue.Text = $"{s.MisreadWaitMs} ms";
            PartialValue.Text = $"{s.PartialWaitMs} ms";
            NavOcrHint.Text = $"{(s.OcrEngine == OcrEngine.Advanced ? "Gelişmiş" : "Windows")} · {s.MisreadWaitMs} ms bekleme";

            ShowConnection();
            NavShortcutsHint.Text = HotkeyTable.KeysFor(s.Hotkeys, HotkeyAction.Screen) is [var screen, ..] ? $"ekranı çevir: {screen.Label}" : "Num tuşları";
            ShowShortcutTexts();
            StreamGreen.IsChecked = controller.StreamBackground == StreamBackground.Green;
            StreamBlack.IsChecked = controller.StreamBackground == StreamBackground.Black;
            StreamMagenta.IsChecked = controller.StreamBackground == StreamBackground.Magenta;
            CheckUpdates.IsChecked = s.CheckForUpdates;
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
        SectionShortcuts.Visibility = tag == "Shortcuts" ? Visibility.Visible : Visibility.Collapsed;
        SectionStream.Visibility = tag == "Stream" ? Visibility.Visible : Visibility.Collapsed;
        SectionGeneral.Visibility = tag == "General" ? Visibility.Visible : Visibility.Collapsed;
        if (tag != "Shortcuts") StopRecording();
        if (tag == "Connection")
        {
            ShowPasscode();
            ShowCaptureWindows();
        }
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
        OnlySpeakerLines = OnlyDialogue.IsChecked == true,
        TranslationDevice = DeviceGpu.IsChecked == true ? TranslationDevice.Gpu : TranslationDevice.Cpu,
    });

    private void OnThreads(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: int count }) Change(s => s with { CpuTranslationThreads = count });
    }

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
            Tone.Good => Color.FromRgb(0x5F, 0xCB, 0x7A),
            Tone.Warning => Color.FromRgb(0xF2, 0xA6, 0x5C),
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

    // Diğer çeviri motorları (DeepL, OpenAI, Claude, yerel yapay zekâ) ---------------------------------------------------

    private void OnOtherEngines(object sender, RoutedEventArgs e)
    {
        var open = OtherPanel.Visibility != Visibility.Visible;
        OtherPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        OtherToggle.Content = open ? "Kapat ‹" : "Ayarla ›";
        OtherStatus.Visibility = Visibility.Collapsed;
        ShowOtherEngine();
    }

    /// <summary>Diğer motorlar kutusunu açar (ekran görüntüsü aracı).</summary>
    internal void ShowOtherEngines()
    {
        if (OtherPanel.Visibility != Visibility.Visible) OnOtherEngines(this, new RoutedEventArgs());
    }

    private static bool IsOther(TranslationEngine engine) => engine is not (TranslationEngine.Gemini or TranslationEngine.Free);

    /// <summary>Diğer motorlar kutusu: seçili motorun anahtarı, modeli, yerel sunucusu. Gemini ya da yerel çeviri seçiliyken yalnız seçim görünür.</summary>
    private void ShowOtherEngine()
    {
        var engine = controller.Settings.Engine;
        OtherDeepL.IsChecked = engine == TranslationEngine.DeepL;
        OtherOpenAi.IsChecked = engine == TranslationEngine.OpenAi;
        OtherClaude.IsChecked = engine == TranslationEngine.Claude;
        OtherLocal.IsChecked = engine == TranslationEngine.Local;
        if (!IsOther(engine))
        {
            OtherHint.Text = "Şu an bunlardan biri seçili değil. Birini seçince çeviri ona geçer; ulaşılamazsa yerel çeviri devreye girer.";
            OtherDetails.Visibility = Visibility.Collapsed;
            return;
        }
        OtherDetails.Visibility = Visibility.Visible;
        var isLocal = engine == TranslationEngine.Local;
        OtherHint.Text = engine switch
        {
            TranslationEngine.DeepL => "Kendi DeepL anahtarınla daha doğal çeviri. Altyazı DeepL'e gider; ulaşılamazsa yerel çeviri devreye girer.",
            TranslationEngine.OpenAi => "OpenAI'ın yapay zekâsı oyunun havasıyla çevirir, adlara dokunmaz. Altyazı kendi anahtarınla gider, ücret OpenAI hesabına yazılır.",
            TranslationEngine.Claude => "Anthropic'in Claude'u oyunun havasıyla çevirir, adlara dokunmaz. Altyazı kendi anahtarınla gider, ücret Anthropic hesabına yazılır.",
            _ => "Bu bilgisayardaki bir yapay zekâ modeli (Ollama ya da LM Studio) çevirir: altyazı bilgisayardan çıkmaz, sınır yok, hız bilgisayara bağlı.",
        } + (engine == TranslationEngine.DeepL ? "" : " Ek talimat Gemini kutusundakiyle aynıdır.");
        var saved = controller.HasKey(engine);
        OtherLocalPanel.Visibility = isLocal ? Visibility.Visible : Visibility.Collapsed;
        if (isLocal)
        {
            if (!LocalAddress.IsKeyboardFocused) LocalAddress.Text = controller.Settings.LocalAiBaseUrl;
            if (!LocalModel.IsKeyboardFocused) LocalModel.Text = controller.Settings.LocalAiModel;
            ShowLocalAddressError();
        }
        OtherKeyLabel.Text = isLocal ? "API anahtarı (isteğe bağlı)" : "API anahtarı";
        OtherKeyState.Text = saved ? "● kayıtlı" : isLocal ? "" : "anahtar yok";
        OtherKeyState.Foreground = (Brush)FindResource(saved ? "YTeal" : "YOrange");
        OtherKeyBox.Visibility = OtherSave.Visibility = saved ? Visibility.Collapsed : Visibility.Visible;
        OtherRemove.Visibility = saved ? Visibility.Visible : Visibility.Collapsed;
        // DeepL'in denemesi bu ayki kullanımı gösterir; ayrı bir "Dene" düğmesi gerekmez.
        OtherTest.Visibility = saved && engine != TranslationEngine.DeepL ? Visibility.Visible : Visibility.Collapsed;
        OtherSave.Content = isLocal ? "Bağlantıyı dene" : "Kaydet ve dene";
        OtherTest.Content = isLocal ? "Bağlantıyı dene" : "Dene";
        var provider = engine.Provider();
        OtherKeyLink.Content = isLocal ? "Ollama'yı indir ↗" : provider is { } named ? $"{named.DisplayName()} API anahtarı al ↗" : "Ücretsiz DeepL API anahtarı al ↗";
        OtherKeyLink.Tag = (provider?.KeyPage() ?? new Uri("https://www.deepl.com/pro-api")).AbsoluteUri;
        OtherModelPanel.Visibility = provider is null || isLocal ? Visibility.Collapsed : Visibility.Visible;
        OtherModels.Children.Clear();
        if (provider is { } p && !isLocal)
        {
            var selected = p.Model(controller.Settings.ModelFor(p)).Id;
            foreach (var option in p.Models())
            {
                var choice = new RadioButton { Content = Localizer.Current[option.Label], Tag = option.Id, Style = (Style)FindResource("YSeg"), GroupName = "OtherModel", IsChecked = option.Id == selected };
                choice.Click += (_, _) => Change(s => s.WithModel(p, option.Id));
                OtherModels.Children.Add(choice);
            }
        }
        if (saved && engine == TranslationEngine.DeepL && OtherPanel.Visibility == Visibility.Visible && OtherStatus.Visibility != Visibility.Visible)
            _ = ShowDeepLUsageAsync();
    }

    private void OnOtherEngine(object sender, RoutedEventArgs e)
    {
        if (loading || sender is not RadioButton { Tag: string tag }) return;
        var engine = Enum.Parse<TranslationEngine>(tag);
        OtherStatus.Visibility = Visibility.Collapsed;
        StatusCard.Visibility = Visibility.Collapsed;
        Change(s => s.WithEngine(engine));
    }

    private void OnOtherKeyLink(object sender, RoutedEventArgs e)
    {
        if (OtherKeyLink.Tag is string url) BrowserLauncher.Open(new Uri(url));
    }

    private void ShowOtherStatus(string message, bool error)
    {
        OtherStatus.Visibility = Visibility.Visible;
        OtherStatus.Text = message;
        OtherStatus.Foreground = (Brush)FindResource(error ? "YOrange" : "YTeal");
    }

    private void ShowAiResult(AiTestResult result, TranslationEngine engine)
    {
        if (result.State == OnlineKeyState.Valid) ShowOtherStatus($"Çalışıyor. Örnek çeviri: {result.Sample}", false);
        else ShowOtherStatus(result.State.Describe(engine, Localizer.Current, controller.Settings.LocalAiServer), true);
    }

    private void ShowDeepLStatus(OnlineKeyCheck check) => ShowOtherStatus(check.State switch
    {
        OnlineKeyState.Valid => $"Bu ay {check.Used:N0} / {check.Limit:N0} karakter kullanıldı.",
        OnlineKeyState.QuotaExceeded => "Bu ayın DeepL hakkı bitti; yenilenene kadar yerel çeviri çevirir.",
        OnlineKeyState.Invalid => "DeepL bu anahtarı kabul etmedi. DeepL hesap sayfasından yeniden kopyala.",
        _ => "DeepL'e ulaşılamadı. İnternet bağlantısını kontrol et.",
    }, check.State is not (OnlineKeyState.Valid or OnlineKeyState.QuotaExceeded));

    private async Task ShowDeepLUsageAsync() => ShowDeepLStatus(await controller.CheckDeepLKeyAsync());

    private async void OnOtherSave(object sender, RoutedEventArgs e)
    {
        var engine = controller.Settings.Engine;
        if (!IsOther(engine)) return;
        OtherSave.IsEnabled = false;
        ShowOtherStatus("Deneniyor…", false);
        try
        {
            if (engine == TranslationEngine.Local)
            {
                CommitLocal();
                ShowAiResult(await controller.TestLocalAiAsync(OtherKeyBox.Password), engine);
                if (controller.HasKey(engine)) OtherKeyBox.Clear();
            }
            else if (engine.Provider() is { } provider)
            {
                var result = await controller.SetAiKeyAsync(provider, OtherKeyBox.Password);
                if (controller.HasKey(engine)) OtherKeyBox.Clear();
                ShowAiResult(result, engine);
            }
            else
            {
                var check = await controller.SetDeepLKeyAsync(OtherKeyBox.Password);
                if (controller.HasDeepLKey) OtherKeyBox.Clear();
                ShowDeepLStatus(check);
            }
        }
        finally
        {
            OtherSave.IsEnabled = engine != TranslationEngine.Local || LocalAiServer.Normalize(LocalAddress.Text) is not null;
            ShowOtherEngine();
        }
    }

    private async void OnOtherTest(object sender, RoutedEventArgs e)
    {
        var engine = controller.Settings.Engine;
        if (engine.Provider() is not { } provider) return;
        var isLocal = engine == TranslationEngine.Local;
        if (isLocal) CommitLocal();
        OtherTest.IsEnabled = false;
        ShowOtherStatus("Deneniyor…", false);
        try
        {
            ShowAiResult(isLocal ? await controller.TestLocalAiAsync() : await controller.TestAiKeyAsync(provider), engine);
        }
        finally
        {
            OtherTest.IsEnabled = true;
        }
    }

    private void OnOtherRemove(object sender, RoutedEventArgs e)
    {
        controller.RemoveKey(controller.Settings.Engine);
        OtherStatus.Visibility = Visibility.Collapsed;
        ShowOtherEngine();
    }

    private void ShowLocalAddressError()
    {
        var invalid = LocalAiServer.Normalize(LocalAddress.Text) is null;
        LocalAddressError.Visibility = invalid ? Visibility.Visible : Visibility.Collapsed;
        LocalAddressError.Text = $"Bu adres geçerli değil. Örnek: {LocalAiServer.OllamaUrl}";
        OtherSave.IsEnabled = !invalid;
        OtherTest.IsEnabled = !invalid;
    }

    /// <summary>Yazılan adres ve model alandan çıkınca ya da Enter'a basınca kaydedilir; her tuşta hat yeniden kurulmaz.</summary>
    private void CommitLocal()
    {
        var address = LocalAddress.Text.Trim();
        var model = LocalModel.Text.Trim();
        var settings = controller.Settings;
        if (address != settings.LocalAiBaseUrl || model != settings.LocalAiModel)
        {
            Change(s => s with { LocalAiBaseUrl = address, LocalAiModel = model });
            OtherStatus.Visibility = Visibility.Collapsed;
        }
        ShowLocalAddressError();
    }

    private void OnLocalChanged(object sender, RoutedEventArgs e) => CommitLocal();

    private void OnLocalKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) CommitLocal();
    }

    private void OnUseOllama(object sender, RoutedEventArgs e) => UseLocalAddress(LocalAiServer.OllamaUrl);

    private void OnUseLmStudio(object sender, RoutedEventArgs e) => UseLocalAddress(LocalAiServer.LmStudioUrl);

    private void UseLocalAddress(string address)
    {
        LocalAddress.Text = address;
        CommitLocal();
    }

    // Dublaj ------------------------------------------------------------------------------------------------------------

    private void OnDubbing(object sender, RoutedEventArgs e)
    {
        if (loading) return;
        if (sender is RadioButton { Tag: string steps } && int.TryParse(steps, out var n)) { controller.SetLocalSteps(n); return; }
        if (sender == NamedOnly) { controller.SetOnlyNamedSpeakers(NamedOnly.IsChecked == true); return; }
        if (sender is ToggleButton && sender != DubbingOn)
        {
            Change(s => s with
            {
                Dubbing = s.Dubbing with
                {
                    CatchUpWithSpeed = CatchUp.IsChecked == true,
                    BatchSpeech = BatchSpeech.IsChecked == true,
                    NormalizeLoudness = LevelAudio.IsChecked == true,
                    DuckGame = DuckGame.IsChecked == true,
                },
            });
            return;
        }
        var engine = VoiceLocal.IsChecked == true ? DubbingEngine.Local : VoiceGoogle.IsChecked == true ? DubbingEngine.Google
            : controller.NaturalDubbingAvailable ? DubbingEngine.Natural : DubbingEngine.Fast;
        Change(s => s with { Dubbing = s.Dubbing with { Enabled = DubbingOn.IsChecked == true, Engine = engine } });
    }

    private void OnVoiceOutput(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string tag }) Change(s => s with { Dubbing = s.Dubbing with { Output = Enum.Parse<DubbingOutput>(tag) } });
    }

    private async void OnGoogleSave(object sender, RoutedEventArgs e)
    {
        if (GoogleKey.Password.Trim().Length == 0) { GoogleStatus.Text = "Anahtarı kutuya yapıştır."; return; }
        GoogleSave.IsEnabled = false;
        GoogleStatus.Text = "Deneniyor…";
        try
        {
            var result = await controller.SaveGoogleTtsKeyAsync(GoogleKey.Password);
            GoogleKey.Clear();
            GoogleStatus.Text = result.State == GoogleTtsState.Valid
                ? $"Anahtar çalışıyor ({result.ChirpVoices} Türkçe Chirp 3 HD sesi)."
                : $"Anahtar kaydedildi ama deneme başarısız: {result.Message}";
        }
        finally
        {
            GoogleSave.IsEnabled = true;
            Load();
        }
    }

    private void OnGoogleRemove(object sender, RoutedEventArgs e)
    {
        controller.RemoveGoogleTtsKey();
        GoogleStatus.Text = "Anahtar kaldırıldı.";
        Load();
    }

    private async void OnPocketDownload(object sender, RoutedEventArgs e) => await controller.DownloadDubbingAsync();

    private void OnOpenCast(object sender, RoutedEventArgs e) => openCast();

    // Yazı tanıma -------------------------------------------------------------------------------------------------------

    private void OnOcr(object sender, RoutedEventArgs e)
    {
        var engine = OcrAdvanced.IsChecked == true ? OcrEngine.Advanced : OcrEngine.Windows;
        var changed = controller.Settings.OcrEngine != engine;
        Change(s => s with { OcrEngine = engine, FastSubtitleDetection = FastDetect.IsChecked == true });
        // İlk seçişte model kendiliğinden iner; inene kadar Windows'un yazı tanıması okur.
        if (changed && engine == OcrEngine.Advanced && !controller.AdvancedOcrInstalled) _ = controller.DownloadAdvancedOcrAsync();
    }

    private async void OnOcrDownload(object sender, RoutedEventArgs e) => await controller.DownloadAdvancedOcrAsync();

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

    private void OnWaitDefaults(object sender, RoutedEventArgs e)
    {
        MisreadWait.Value = SubtitlePipeline.PackWaitMs;
        PartialWait.Value = SubtitlePipeline.CleanWaitMs;
    }

    // PS5 bağlantısı ----------------------------------------------------------------------------------------------------

    /// <summary>Görüntü kaynağı: yalnız seçili kaynağın seçenekleri görünür.</summary>
    private void ShowConnection()
    {
        var s = controller.Settings;
        var window = s.FrameSource == FrameSource.RemotePlayWindow;
        var capture = s.FrameSource == FrameSource.CaptureWindow;
        var ps5 = s.FrameSource == FrameSource.Ps5;
        SourceWindow.IsChecked = window;
        SourcePs5.IsChecked = ps5;
        SourceCapture.IsChecked = capture;
        WindowPanel.Visibility = window ? Visibility.Visible : Visibility.Collapsed;
        CapturePanel.Visibility = capture ? Visibility.Visible : Visibility.Collapsed;
        Ps5Panel.Visibility = ps5 ? Visibility.Visible : Visibility.Collapsed;
        PasscodeCard.Visibility = ps5 ? Visibility.Visible : Visibility.Collapsed;
        AppAutomatic.IsChecked = s.RemotePlayApp == RemotePlayApp.Automatic;
        AppSony.IsChecked = s.RemotePlayApp == RemotePlayApp.Sony;
        AppChiaki.IsChecked = s.RemotePlayApp == RemotePlayApp.Chiaki;
        if (window)
        {
            var sony = controller.RemotePlayInstalled(RemotePlayApp.Sony);
            var chiaki = controller.RemotePlayInstalled(RemotePlayApp.Chiaki);
            SonyInstalled.Visibility = sony ? Visibility.Visible : Visibility.Collapsed;
            SonyDownload.Visibility = sony ? Visibility.Collapsed : Visibility.Visible;
            ChiakiInstalled.Visibility = chiaki ? Visibility.Visible : Visibility.Collapsed;
            ChiakiDownload.Visibility = chiaki ? Visibility.Collapsed : Visibility.Visible;
        }
        Ps5LinkRow.Visibility = controller.NeedsPs5Link ? Visibility.Visible : Visibility.Collapsed;
        CaptureChoice.Content = s.CaptureWindow is { } target ? $"{target.Title} ({target.ProcessName})  ▾" : "Pencere seç  ▾";
        ConnectionText.Text = controller.Ps5StatusText;
        NavConnectionHint.Text = window ? s.RemotePlayApp switch
        {
            RemotePlayApp.Chiaki => "chiaki-ng penceresi",
            RemotePlayApp.Sony => "PS Remote Play penceresi",
            _ => "Remote Play penceresi",
        } : capture ? "seçilen pencere" : "PS5 ikinci hesap";
    }

    private void OnSource(object sender, RoutedEventArgs e)
    {
        if (loading || sender is not RadioButton { Tag: string tag }) return;
        Change(s => s with { FrameSource = Enum.Parse<FrameSource>(tag) });
        ShowCaptureWindows();
        ShowPasscode();
    }

    private void OnRemoteApp(object sender, RoutedEventArgs e)
    {
        if (!loading && sender is RadioButton { Tag: string tag }) Change(s => s with { RemotePlayApp = Enum.Parse<RemotePlayApp>(tag) });
    }

    private void OnDownloadSony(object sender, RoutedEventArgs e) => BrowserLauncher.Open(new Uri(AppController.SonyRemotePlayDownload));

    private void OnDownloadChiaki(object sender, RoutedEventArgs e) => BrowserLauncher.Open(new Uri(AppController.ChiakiDownload));

    /// <summary>"Hesabı bağla": kurulum sihirbazı ikinci hesap adımından açılır.</summary>
    private void OnLinkPs5(object sender, RoutedEventArgs e) => controller.LinkPs5Account();

    private IReadOnlyList<WindowCaptureTarget> captureWindows = [];

    /// <summary>Okunabilecek pencereler (yalnız "seçilen pencere" kaynağında aranır).</summary>
    private void ShowCaptureWindows()
    {
        if (controller.Settings.FrameSource != FrameSource.CaptureWindow) return;
        captureWindows = controller.AvailableCaptureWindows();
        CaptureEmpty.Visibility = captureWindows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnRefreshWindows(object sender, RoutedEventArgs e) => ShowCaptureWindows();

    private void OnCaptureChoice(object sender, RoutedEventArgs e)
    {
        ShowCaptureWindows();
        var saved = controller.Settings.CaptureWindow;
        var menu = new ContextMenu { Style = (Style)FindResource("YMenu"), PlacementTarget = CaptureChoice, Placement = PlacementMode.Bottom };
        foreach (var target in captureWindows)
        {
            var item = new MenuItem { Header = $"{target.Title} ({target.ProcessName})", Style = (Style)FindResource("YMenuItem"), IsChecked = target == saved };
            item.Click += (_, _) => Change(s => s with { CaptureWindow = target });
            menu.Items.Add(item);
        }
        if (menu.Items.Count == 0)
            menu.Items.Add(new MenuItem { Header = "Uygun pencere yok", Style = (Style)FindResource("YMenuItem"), IsEnabled = false });
        menu.IsOpen = true;
    }

    /// <summary>PS5 giriş şifresi kayıtlıysa yalnız "kayıtlı" görünür; şifrenin kendisi geri okunmaz.</summary>
    private void ShowPasscode()
    {
        if (controller.Settings.FrameSource != FrameSource.Ps5) return;
        var saved = controller.HasLoginPasscode;
        NewPasscode.Visibility = saved ? Visibility.Collapsed : Visibility.Visible;
        SavedPasscode.Visibility = saved ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnPasscodeSave(object sender, RoutedEventArgs e)
    {
        var accepted = controller.SetLoginPasscode(PasscodeBox.Password);
        PasscodeError.Visibility = accepted ? Visibility.Collapsed : Visibility.Visible;
        if (accepted) PasscodeBox.Clear();
        ShowPasscode();
    }

    private void OnPasscodeRemove(object sender, RoutedEventArgs e)
    {
        controller.RemoveLoginPasscode();
        ShowPasscode();
    }

    // Kısayollar --------------------------------------------------------------------------------------------------------

    /// <summary>Yeni tuşu bekleyen yuva; null ise beklenmiyor.</summary>
    private (HotkeyAction Action, int Slot, Button Button)? recording;
    private readonly Dictionary<(HotkeyAction, int), Button> shortcutButtons = [];

    /// <summary>Her iş bir satır, iki düğme (iki tuş).</summary>
    private void BuildShortcuts()
    {
        foreach (var action in HotkeyText.Order)
        {
            var row = ShortcutGrid.RowDefinitions.Count;
            ShortcutGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var name = new TextBlock { Text = ShortcutName(action), Style = (Style)FindResource("YRowTitle"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 8) };
            Grid.SetRow(name, row);
            ShortcutGrid.Children.Add(name);
            for (var slot = 0; slot < HotkeyTable.SlotCount; slot++)
            {
                var button = new Button
                {
                    Style = (Style)FindResource("YGhostButton"), MinWidth = 150, Height = 32, FontFamily = (FontFamily)FindResource("YMono"), FontSize = 12.5,
                    Margin = new Thickness(slot == 0 ? 0 : 8, 0, 0, 8), Tag = (action, slot),
                };
                button.Click += OnShortcutClick;
                button.LostKeyboardFocus += (_, _) => { if (recording?.Button == button) StopRecording(); };
                Grid.SetRow(button, row);
                Grid.SetColumn(button, 1 + slot);
                ShortcutGrid.Children.Add(button);
                shortcutButtons[(action, slot)] = button;
            }
        }
    }

    private static string ShortcutLabel(HotkeyKey? key) => key?.Label ?? "—";

    /// <summary>Satır adı; ek alanlar Okuma alanı sayfasındaki gibi "Alan 1" diye geçer.</summary>
    private static string ShortcutName(HotkeyAction action) => action switch
    {
        HotkeyAction.ExtraRegion1 => "Alan 1'i çevir",
        HotkeyAction.ExtraRegion2 => "Alan 2'yi çevir",
        HotkeyAction.ExtraRegion3 => "Alan 3'ü çevir",
        HotkeyAction.Snapshot => "Okuma alanındaki görüntüyü yenile",
        _ => HotkeyText.Name(action),
    };

    private void ShowShortcutTexts()
    {
        foreach (var ((action, slot), button) in shortcutButtons)
            if (recording?.Button != button) button.Content = ShortcutLabel(HotkeyTable.KeyFor(controller.Settings.Hotkeys, action, slot));
    }

    private void OnShortcutClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ValueTuple<HotkeyAction, int> tag } button) return;
        if (recording?.Button == button)
        {
            StopRecording();
            return;
        }
        StopRecording();
        ShowShortcutMessage(null, null);
        recording = (tag.Item1, tag.Item2, button);
        button.Content = "tuşlara bas…";
        // Okuma sürerken basılan tuş kısayol olarak çalışmasın, buraya gelsin.
        controller.HotkeysPaused = true;
        button.Focus();
    }

    /// <summary>Yeni tuşu beklemeyi bırakır; düğme kayıtlı tuşu gösterir, kısayollar yeniden tutulur.</summary>
    private void StopRecording()
    {
        if (recording is not { } current) return;
        recording = null;
        current.Button.Content = ShortcutLabel(HotkeyTable.KeyFor(controller.Settings.Hotkeys, current.Action, current.Slot));
        controller.HotkeysPaused = false;
    }

    private void OnShortcutKey(object sender, KeyEventArgs e)
    {
        if (recording is not { } current) return;
        e.Handled = true;
        var key = e.Key switch { Key.System => e.SystemKey, Key.ImeProcessed => e.ImeProcessedKey, _ => e.Key };
        // Değiştirici tek başına basıldı: asıl tuş bekleniyor.
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin) return;
        var held = Keyboard.Modifiers;
        if (held == ModifierKeys.None && key == Key.Escape)
        {
            StopRecording();
            return;
        }
        if (held == ModifierKeys.None && key is Key.Back or Key.Delete)
        {
            AssignShortcut(current, null);
            return;
        }
        var modifiers = HotkeyModifiers.None;
        if (held.HasFlag(ModifierKeys.Control)) modifiers |= HotkeyModifiers.Control;
        if (held.HasFlag(ModifierKeys.Alt)) modifiers |= HotkeyModifiers.Alt;
        if (held.HasFlag(ModifierKeys.Shift)) modifiers |= HotkeyModifiers.Shift;
        var chosen = new HotkeyKey(modifiers, (uint)KeyInterop.VirtualKeyFromKey(key));
        // Win tuşlu birleşimler Windows'a aittir.
        var problem = held.HasFlag(ModifierKeys.Windows) ? HotkeyProblem.Reserved : HotkeyTable.Validate(chosen);
        if (problem != HotkeyProblem.None)
        {
            ShowShortcutMessage(null, problem switch
            {
                HotkeyProblem.NeedsModifier => "Bu tuşu Ctrl+Shift, Alt ya da Alt+Shift ile kullan; başka uygulamalarda yazarken karışmasın.",
                HotkeyProblem.AltGr => "Ctrl+Alt çoğu klavyede AltGr'dir, # ve { gibi işaretleri engeller. Ctrl+Shift kullan.",
                HotkeyProblem.Reserved => "Bu kısayolu Windows kullanıyor.",
                _ => "Bu tuş kısayol olamaz.",
            });
            return;
        }
        AssignShortcut(current, chosen);
    }

    private void AssignShortcut((HotkeyAction Action, int Slot, Button Button) target, HotkeyKey? key)
    {
        // Kısayollar bırakılmışken denenir: alınamıyorsa tuşu başka bir uygulama tutuyordur.
        var handle = Window.GetWindow(this) is { } window ? new WindowInteropHelper(window).Handle : IntPtr.Zero;
        var busy = key is not null && handle != IntPtr.Zero && !GlobalHotkeys.IsAvailable(handle, key);
        var choices = HotkeyTable.Assign(controller.Settings.Hotkeys, target.Action, target.Slot, key, out var displaced);
        recording = null;
        controller.Settings = controller.Settings with { Hotkeys = choices };
        controller.HotkeysPaused = false;
        ShowShortcutTexts();
        var moved = displaced is { } from && key is not null ? $"{key.Label} buraya “{ShortcutName(from)}” işinden alındı." : null;
        var taken = busy && key is not null ? $"{key.Label} başka bir uygulamada kullanılıyor; o uygulama açıkken çalışmayabilir." : null;
        ShowShortcutMessage(moved, taken);
    }

    private void OnShortcutDefaults(object sender, RoutedEventArgs e)
    {
        StopRecording();
        ShowShortcutMessage(null, null);
        controller.Settings = controller.Settings with { Hotkeys = [] };
    }

    private void ShowShortcutMessage(string? message, string? error)
    {
        ShortcutMessage.Text = message ?? "";
        ShortcutMessage.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
        ShortcutError.Text = error ?? "";
        ShortcutError.Visibility = error is null ? Visibility.Collapsed : Visibility.Visible;
    }

    // Yayın -------------------------------------------------------------------------------------------------------------

    private static void Copy(System.Windows.Controls.TextBox box, Button button)
    {
        try
        {
            Clipboard.SetText(box.Text);
            button.Content = "Kopyalandı";
        }
        catch (System.Runtime.InteropServices.COMException) { }
    }

    private void OnObsCopy(object sender, RoutedEventArgs e) => Copy(ObsAddress, ObsCopy);

    private void OnNetworkObsCopy(object sender, RoutedEventArgs e) => Copy(NetworkObsAddress, NetworkObsCopy);

    private void OnStreamBackground(object sender, RoutedEventArgs e)
    {
        if (!loading && sender is RadioButton { Tag: string tag } && Enum.TryParse<StreamBackground>(tag, out var background))
            controller.StreamBackground = background;
    }

    private void OnOpenStreamWindow(object sender, RoutedEventArgs e) => StreamWindow.Open(controller);

    // Genel -------------------------------------------------------------------------------------------------------------

    private void OnOpenData(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{DataFolder.Root}\"") { UseShellExecute = true }); }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException) { }
    }

    private void OnCheckUpdates(object sender, RoutedEventArgs e)
    {
        if (loading) return;
        controller.Settings = controller.Settings with { CheckForUpdates = CheckUpdates.IsChecked == true };
    }

    private void OnAbout(object sender, RoutedEventArgs e) => AboutWindow.Open(Window.GetWindow(this));

    private void OnReset(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(Window.GetWindow(this)!, "Kayıtlı PS5, hesap ve TV bağlantısı silinecek. Ayarlar, sesler ve geçmiş kalır.",
            "Kurulum baştan yapılsın mı?", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
        if (answer == MessageBoxResult.OK) controller.ResetSetup();
    }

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
