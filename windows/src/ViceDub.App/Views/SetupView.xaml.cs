// SPDX-License-Identifier: AGPL-3.0-only

using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using CouchSubs.Core;
using CouchSubs.Shell;
using ViceDub.App.Services;

namespace ViceDub.App.Views;

/// <summary>
/// ViceDub'ın ilk açılış kurulumu. Remote Play yolu asıl yol: ikinci PSN hesabı ve PS5 eşleştirmesi yalnız "gelişmiş" seçilirse
/// (eski sihirbaza geçilir). Türkçe ses adımı ekran kartına göre seçenek sunar; büyük indirme arkada sürer, kullanıcı
/// beklemeden Canlı sayfasına geçer.
/// </summary>
public partial class SetupView : UserControl
{
    private static readonly string[] Titles = ["Hoş geldin", "Oyun penceresi", "Çeviri", "Türkçe ses", "Oyundaki ayarlar"];
    private readonly AppController controller;
    private int step;

    public SetupView(AppController controller)
    {
        this.controller = controller;
        InitializeComponent();
        controller.PropertyChanged += OnChanged;
        Unloaded += (_, _) => controller.PropertyChanged -= OnChanged;
        ShowGpu();
        ShowSources();
        ShowVoiceChoices();
        GameSteps.ItemsSource = new[]
        {
            new GameStep(1, "Altyazıları ve konuşan adını aç", "GTA 6 › Ayarlar › Altyazılar: Altyazılar açık, konuşan adı açık."),
            new GameStep(2, "Remote Play penceresini büyük tut", "ViceDub altyazıyı o pencereden okur; küçültülmüş pencere okunamaz."),
            new GameStep(3, "Sesi bu bilgisayardan dinle", "Kulaklığın bu bilgisayara bağlı olsun. Türkçe ses oyunun sesinin üstüne eklenir."),
            new GameStep(4, "İstersen İngilizce konuşmayı kıs", "GTA 6 › Ayarlar › Ses › Diyalog. Müzik ve efektler olduğu gibi kalır."),
        };
        Show();
    }

    public sealed record GameStep(int Number, string Title, string Hint);

    /// <summary>Ekran görüntüsü aracı için: belli bir adımı gösterir.</summary>
    internal int Step
    {
        get => step;
        set
        {
            step = Math.Clamp(value, 0, Titles.Length - 1);
            Show();
        }
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppController.ModelInstalled) or nameof(AppController.ModelDownloading) or nameof(AppController.ModelProgress)
            or nameof(AppController.ModelError) or nameof(AppController.DubbingProgress) or nameof(AppController.DubbingDownloading)
            or nameof(AppController.DubbingInstalled))
        {
            ShowModel();
            ShowReady();
        }
    }

    private void Show()
    {
        WelcomePanel.Visibility = step == 0 ? Visibility.Visible : Visibility.Collapsed;
        SourcePanel.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        TranslationPanel.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        VoicePanel.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;
        GamePanel.Visibility = step == 4 ? Visibility.Visible : Visibility.Collapsed;
        BackButton.Visibility = step == 0 ? Visibility.Hidden : Visibility.Visible;
        NextButton.Content = step == 0 ? "Başla" : step == Titles.Length - 1 ? "Bitti" : "Devam";
        Counter.Text = $"Adım {step + 1} / {Titles.Length}";
        Progress.Value = (step + 1.0) / Titles.Length;
        ShowSteps();
        ShowModel();
        ShowKey();
        ShowReady();
    }

    /// <summary>Soldaki adım listesi: tamamlananlar ✓, şimdiki vurgulu, sıradakiler soluk.</summary>
    private void ShowSteps()
    {
        StepList.Children.Clear();
        for (var i = 0; i < Titles.Length; i++)
        {
            var (done, now) = (i < step, i == step);
            var mark = new TextBlock
            {
                Text = done ? "✓" : (i + 1).ToString(), FontSize = 12, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Foreground = (System.Windows.Media.Brush)FindResource(now ? "YOnPink" : done ? "YText" : "YDim"),
            };
            var dot = new Border
            {
                Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Child = mark, VerticalAlignment = VerticalAlignment.Center,
                Background = (System.Windows.Media.Brush)FindResource(now ? "YPink" : done ? "YBg3" : "YBg2"),
            };
            var label = new TextBlock
            {
                Text = Titles[i], Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 14,
                Foreground = (System.Windows.Media.Brush)FindResource(now ? "YText" : done ? "YMuted" : "YDim"),
                FontWeight = now ? FontWeights.SemiBold : FontWeights.Normal,
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            row.Children.Add(dot);
            row.Children.Add(label);
            StepList.Children.Add(row);
        }
    }

    private async void OnNext(object sender, RoutedEventArgs e)
    {
        switch (step)
        {
            case 0:
                // Çeviri modeli büyük: kullanıcı diğer adımlarla uğraşırken arkada iner.
                controller.StartModelDownload();
                break;
            case 1:
                if (SourcePs5.IsChecked == true)
                {
                    controller.Settings = controller.Settings with { FrameSource = FrameSource.Ps5 };
                    controller.StartModelDownload();
                    controller.Step = OnboardingStep.SecondAccount; // eski sihirbaz: PSN girişi, PS5 eşleştirmesi
                    return;
                }
                controller.Settings = controller.Settings with
                {
                    FrameSource = FrameSource.RemotePlayWindow,
                    RemotePlayApp = SourceChiaki.IsChecked == true ? RemotePlayApp.Chiaki : RemotePlayApp.Sony,
                    Output = SubtitleOutput.Computer,
                };
                break;
            case 3:
                ApplyVoiceChoice();
                break;
            case 4:
                controller.Step = OnboardingStep.Done;
                return;
        }
        Step = step + 1;
        await Task.CompletedTask;
    }

    private void OnBack(object sender, RoutedEventArgs e) => Step = step - 1;

    // ---- 1. Hoş geldin ----

    private void ShowGpu()
    {
        var gpu = VoiceEngineInstaller.Gpu;
        GpuText.Text = VoiceEngineInstaller.Unsupported is { } reason
            ? gpu is null
                ? "Bu bilgisayarda NVIDIA ekran kartı yok; daha sade bir Türkçe sesle çalışır."
                : reason + ". Daha sade bir Türkçe sesle çalışır."
            : $"Bu bilgisayarda {gpu!.Name} var: karakterlere özel sesler kullanılabilir.";
    }

    // ---- 2. Görüntü kaynağı ----

    private void ShowSources()
    {
        var sony = controller.RemotePlayInstalled(RemotePlayApp.Sony);
        var chiaki = controller.RemotePlayInstalled(RemotePlayApp.Chiaki);
        SonyInstalled.Visibility = sony ? Visibility.Visible : Visibility.Collapsed;
        SonyDownload.Visibility = sony ? Visibility.Collapsed : Visibility.Visible;
        ChiakiInstalled.Visibility = chiaki ? Visibility.Visible : Visibility.Collapsed;
        ChiakiDownload.Visibility = chiaki ? Visibility.Collapsed : Visibility.Visible;
        if (chiaki && !sony) SourceChiaki.IsChecked = true;
    }

    private void OnDownloadSony(object sender, RoutedEventArgs e) => BrowserLauncher.Open(new Uri(AppController.SonyRemotePlayDownload));

    private void OnDownloadChiaki(object sender, RoutedEventArgs e) => BrowserLauncher.Open(new Uri(AppController.ChiakiDownload));

    // ---- 3. Çeviri ----

    private void ShowModel()
    {
        if (controller.ModelInstalled)
        {
            ModelTitle.Text = "Çeviri modeli hazır";
            ModelHint.Text = "Altyazılar internetsiz de çevrilir.";
            ModelProgress.Visibility = Visibility.Collapsed;
        }
        else if (controller.ModelError is { } error)
        {
            ModelTitle.Text = "Çeviri modeli inemedi";
            ModelHint.Text = error + " İnternet bağlantını denetleyip Geri ve Devam ile yeniden dene.";
            ModelProgress.Visibility = Visibility.Collapsed;
        }
        else
        {
            ModelTitle.Text = "Çeviri modeli iniyor";
            ModelHint.Text = $"%{controller.ModelProgress * 100:0}. Beklemene gerek yok, sonraki adımlara geçebilirsin.";
            ModelProgress.Visibility = Visibility.Visible;
            ModelProgress.Value = controller.ModelProgress;
        }
    }

    private void ShowKey() =>
        KeyState.Text = controller.HasKey(TranslationEngine.Gemini) ? "Gemini anahtarı kayıtlı" : "";

    private void OnGetKey(object sender, RoutedEventArgs e) => BrowserLauncher.Open(new Uri("https://aistudio.google.com/apikey"));

    private async void OnSaveKey(object sender, RoutedEventArgs e)
    {
        var key = KeyBox.Password.Trim();
        if (key.Length == 0)
        {
            KeyState.Text = "Önce anahtarı kutuya yapıştır.";
            return;
        }
        SaveKeyButton.IsEnabled = false;
        KeyState.Text = "Deneniyor…";
        try
        {
            var result = await controller.SetAiKeyAsync(AiProvider.Gemini, key);
            KeyBox.Clear();
            if (result.State is OnlineKeyState.Valid or OnlineKeyState.QuotaExceeded or OnlineKeyState.Busy)
            {
                controller.ChooseFreeGemini();
                KeyState.Text = result.State == OnlineKeyState.Valid ? "Anahtar çalışıyor, çeviri Gemini ile yapılacak." : "Anahtar kaydedildi (şu an yoğun; sonra kendiliğinden dener).";
            }
            else
            {
                KeyState.Text = result.State switch
                {
                    OnlineKeyState.Invalid => "Anahtar geçersiz. AI Studio'dan kopyaladığın anahtarı yeniden yapıştır.",
                    OnlineKeyState.Unreachable => "Google'a ulaşılamadı. İnternetini (ve VPN'i) denetle.",
                    _ => "Anahtar denenemedi.",
                };
            }
        }
        finally { SaveKeyButton.IsEnabled = true; }
    }

    // ---- 4. Türkçe ses ----

    private void ShowVoiceChoices()
    {
        var high = VoiceEngineInstaller.CanInstall;
        VoiceHigh.Visibility = high ? Visibility.Visible : Visibility.Collapsed;
        VoiceLead.Text = high
            ? $"Hafif sesle hemen başlarsın. {VoiceEngineInstaller.Gpu!.Name} varsa daha doğal ses isteğe bağlıdır, ilk açılışta inmez."
            : (VoiceEngineInstaller.Unsupported is { } reason ? reason + ". " : "") + "Hafif sesle devam edebilirsin; altyazı her durumda çalışır.";
        VoiceLightHint.Text = controller.NaturalDubbingAvailable
            ? "Ekran kartı gerekmez. 6 ses, daha sade. Bir kez iner: 440 MB. Oyun hemen bu sesle açılır."
            : "Windows'un kendi Türkçe sesi: indirme yok, daha mekanik.";
        VoiceLight.IsChecked = true;
    }

    private void ApplyVoiceChoice()
    {
        var dubbing = controller.Settings.Dubbing;
        dubbing = VoiceOff.IsChecked == true
            ? dubbing with { Enabled = false }
            : VoiceHigh.IsChecked == true
                ? dubbing with { Enabled = true, Engine = DubbingEngine.Local }
                : dubbing with { Enabled = true, Engine = controller.NaturalDubbingAvailable ? DubbingEngine.Natural : DubbingEngine.Fast };
        controller.Settings = controller.Settings with { Dubbing = dubbing };
        // Kurulum arkada başlar; ilerleme Canlı sayfasında görünür, hata olursa orada "Yeniden dene" çıkar.
        if (dubbing.Enabled && !controller.DubbingInstalled && controller.DubbingDownloadBytes > 0)
            _ = InstallInBackground();
    }

    private async Task InstallInBackground()
    {
        try { await controller.DownloadDubbingAsync(); }
        catch (Exception error) { StartupGuard.Log("Ses motoru kurulamadı", error); }
    }

    // ---- 5. Oyundaki ayarlar ----

    private void ShowReady()
    {
        var notes = new List<string>();
        if (!controller.ModelInstalled && controller.ModelDownloading)
            notes.Add($"Çeviri modeli iniyor (%{controller.ModelProgress * 100:0}); bitince çeviri başlar.");
        if (controller.DubbingDownloading)
            notes.Add($"Türkçe ses arkada kuruluyor (%{controller.DubbingProgress * 100:0}); ilerlemesi Canlı sayfasında görünür.");
        ReadyNote.Text = string.Join(" ", notes);
        ReadyNote.Visibility = notes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
