// SPDX-License-Identifier: AGPL-3.0-only

using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using CouchSubs.Core;
using CouchSubs.Shell;

namespace ViceDub.App.Views;

/// <summary>
/// ViceDub'ın Okuma alanı sayfası: solda oyunun canlı görüntüsü ve fareyle çizilen çerçeve, sağda altyazı alanının hazır
/// yerleri, ek alanlar (görev, telefon, bildirim), oyuna kayıtlı alanlar ve tuşla çeviri. Eski ayar penceresinin
/// "Altyazı alanı" sekmesinin yerini alır; ayarlar <see cref="AppController.Settings"/>'e hemen yazılır.
/// </summary>
public partial class AreaPage : UserControl
{
    /// <summary>Ek alanlar ilk açıldığında (sağ üst köşe, sağ alt köşe, ekranın ortası) bu yerlerle başlar.</summary>
    private static readonly CropRegion[] ExtraDefaults = [new(0.05, 0.28, 0.60, 0.97), new(0.72, 0.95, 0.60, 0.97), new(0.35, 0.65, 0.30, 0.70)];

    /// <summary>Önizleme oyunun görüntüsüyle en çok saniyede dört kez yenilenir (okuma hattına iş eklemez).</summary>
    private const int PreviewIntervalMs = 250;

    private readonly AppController controller;
    private readonly Action openShortcuts;
    private bool loading = true;
    /// <summary>Çerçevesi düzenlenen alan: 0 altyazı, 1-3 ek alanlar.</summary>
    private int area;
    private long lastPreview;

    public AreaPage(AppController controller, Action openShortcuts)
    {
        this.controller = controller;
        this.openShortcuts = openShortcuts;
        InitializeComponent();
        var settings = controller.Settings;
        (settings.FreeAreaTarget switch { ResultTarget.Pc => FreePc, ResultTarget.Both => FreeBoth, _ => FreeTv }).IsChecked = true;
        ShowFrame(controller.LastFrame);
        ShowArea(0);
        ShowProfile();
        ShowShortcutTexts();
        loading = false;
        Loaded += (_, _) =>
        {
            controller.PropertyChanged += OnControllerChanged;
            controller.SnapshotRequested += OnSnapshot;
        };
        Unloaded += (_, _) =>
        {
            controller.PropertyChanged -= OnControllerChanged;
            controller.SnapshotRequested -= OnSnapshot;
        };
    }

    private void OnControllerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppController.LastFrame)) ShowLiveFrame();
        if (e.PropertyName == nameof(AppController.Settings)) ShowShortcutTexts();
        if (e.PropertyName is nameof(AppController.AreaProfileGame) or nameof(AppController.AreaProfileUnsaved) or nameof(AppController.AreaProfileTarget))
            ShowProfile();
        // Oyun değişince alanlar profilden gelir ya da genel alanlara dönülür: açık alan yeni yeri gösterir.
        if (e.PropertyName == nameof(AppController.AreaProfileGame) && !Region.IsDragging) ShowArea(area);
    }

    private void Update(Func<UserSettings, UserSettings> change)
    {
        if (!loading) controller.Settings = change(controller.Settings);
    }

    // Görüntü ---------------------------------------------------------------------------------------------------------

    private void ShowLiveFrame()
    {
        if (!IsLoaded || Region.IsDragging || controller.LastFrame is not { } frame) return;
        var now = Environment.TickCount64;
        if (now - lastPreview < PreviewIntervalMs) return;
        lastPreview = now;
        ShowFrame(frame);
    }

    private void ShowFrame(CouchSubs.Core.Frame? frame)
    {
        Region.Frame = frame;
        FrameState.Text = frame is null ? "görüntü yok · okuma başlayınca gelir" : $"{frame.Width}×{frame.Height} · canlı";
        FitPicker();
    }

    private void OnSnapshot() => Dispatcher.Invoke(() => ShowFrame(controller.LastFrame));

    private void OnRefresh(object sender, RoutedEventArgs e) => ShowFrame(controller.LastFrame);

    private void OnPickerHostSize(object sender, SizeChangedEventArgs e) => FitPicker();

    /// <summary>Önizleme genişliğe göre boy alır; sayfaya sığmazsa genişliği kısılır, böylece hep tamamı görünür.</summary>
    private void FitPicker()
    {
        if (PickerHost.ActualHeight <= 0) return;
        var frame = controller.LastFrame;
        var aspect = frame is { Height: > 0 } ? (double)frame.Width / frame.Height : 16.0 / 9;
        Region.MaxWidth = Math.Max(200, PickerHost.ActualHeight * aspect);
    }

    // Alanlar ---------------------------------------------------------------------------------------------------------

    private void OnArea(object sender, RoutedEventArgs e)
    {
        if (!loading && sender is RadioButton { Tag: string tag }) ShowArea(int.Parse(tag));
    }

    /// <summary>Seçilen alanın çerçevesini ve ayarlarını gösterir; ek alan kapalıysa çerçeve düzenlenemez.</summary>
    private void ShowArea(int slot)
    {
        area = slot;
        var wasLoading = loading;
        loading = true;
        var settings = controller.Settings;
        SubtitleOptions.Visibility = slot == 0 ? Visibility.Visible : Visibility.Collapsed;
        ExtraOptions.Visibility = slot == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (slot == 0)
        {
            ShowPreset();
            KeepCentered.IsChecked = settings.KeepAreaCentered;
            Region.IsEnabled = true;
            Region.DefaultRegion = new CropRegion();
            Region.Centered = settings.KeepAreaCentered;
            Region.ShowRegion(settings.Region);
        }
        else
        {
            var extra = settings.ExtraRegion(slot);
            ExtraTitle.Text = $"Alan {slot}";
            UseArea.IsChecked = extra is not null;
            ExtraLive.IsChecked = settings.ExtraLive(slot);
            (settings.ExtraTarget(slot) switch { ResultTarget.Pc => ExtraPc, ResultTarget.Both => ExtraBoth, _ => ExtraTv }).IsChecked = true;
            Region.IsEnabled = extra is not null;
            Region.DefaultRegion = ExtraDefaults[slot - 1];
            Region.Centered = false;
            Region.ShowRegion(extra ?? ExtraDefaults[slot - 1]);
        }
        ShowAreaHint();
        loading = wasLoading;
    }

    /// <summary>
    /// Çerçeve elle değişti. Altyazı alanında seçim, alan bir hazır yerle aynıysa ("Alanı sıfırla") o, değilse "özel" olur.
    /// </summary>
    private void OnRegion(object? sender, CropRegion region)
    {
        var slot = area;
        Update(s => slot == 0 ? s with { Region = region, AreaPreset = AreaPresets.Matching(region) } : s.WithExtraRegion(slot, region));
        if (slot == 0) ShowPreset();
    }

    private void OnReset(object sender, RoutedEventArgs e)
    {
        if (Region.IsEnabled) Region.Region = Region.DefaultRegion;
    }

    /// <summary>Altyazı alanının hazır seçimi işaretlenir; "özel"de kaydırıcılar alanı gösterir.</summary>
    private void ShowPreset()
    {
        var wasLoading = loading;
        loading = true;
        var settings = controller.Settings;
        (settings.AreaPreset switch
        {
            AreaPreset.Top => PresetTop,
            AreaPreset.Full => PresetFull,
            AreaPreset.Custom => PresetCustom,
            _ => PresetBottom,
        }).IsChecked = true;
        CustomPanel.Visibility = settings.AreaPreset == AreaPreset.Custom ? Visibility.Visible : Visibility.Collapsed;
        var (position, height) = settings.Region.VerticalPercent();
        VerticalPosition.Value = Math.Clamp(Math.Round(position), VerticalPosition.Minimum, VerticalPosition.Maximum);
        AreaHeight.Value = Math.Clamp(Math.Round(height), AreaHeight.Minimum, AreaHeight.Maximum);
        ShowVerticalValues();
        loading = wasLoading;
    }

    private void ShowVerticalValues()
    {
        if (VerticalValue is null || HeightValue is null) return;
        VerticalValue.Text = $"%{(int)Math.Round(VerticalPosition.Value)}";
        HeightValue.Text = $"%{(int)Math.Round(AreaHeight.Value)}";
    }

    /// <summary>Hazır yer alanı değiştirir; "özel"de kayıtlı alan kalır, kaydırıcılar açılır.</summary>
    private void OnPreset(object sender, RoutedEventArgs e)
    {
        if (loading || area != 0 || sender is not RadioButton { Tag: string tag }) return;
        var preset = Enum.Parse<AreaPreset>(tag);
        Update(s => s.WithAreaPreset(preset));
        Region.ShowRegion(controller.Settings.Region);
        ShowPreset();
    }

    /// <summary>Özel alanın dikey konumu ya da yüksekliği değişti; sol ve sağ kenar olduğu gibi kalır.</summary>
    private void OnVertical(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        ShowVerticalValues();
        if (loading || area != 0) return;
        var region = controller.Settings.Region.WithVertical(Math.Round(VerticalPosition.Value), Math.Round(AreaHeight.Value));
        Update(s => s.WithCustomRegion(region));
        Region.ShowRegion(region);
    }

    /// <summary>Ortada tut: açıkken altyazı alanı ortadan boyutlanır; kapalıyken yalnız tutulan kenar oynar.</summary>
    private void OnKeepCentered(object sender, RoutedEventArgs e)
    {
        if (loading || area != 0) return;
        var on = KeepCentered.IsChecked == true;
        Update(s => s with { KeepAreaCentered = on });
        Region.Centered = on;
        ShowAreaHint();
    }

    private void OnUseArea(object sender, RoutedEventArgs e)
    {
        if (loading || area == 0) return;
        var on = UseArea.IsChecked == true;
        Region.IsEnabled = on;
        var slot = area;
        var region = Region.Region;
        Update(s => s.WithExtraRegion(slot, on ? region : null));
    }

    /// <summary>Ek alan tuşa basmadan da sürekli okunsun (görev, telefon mesajı, bildirim).</summary>
    private void OnExtraLive(object sender, RoutedEventArgs e)
    {
        if (loading || area == 0) return;
        var slot = area;
        var live = ExtraLive.IsChecked == true;
        Update(s => s.WithExtraLive(slot, live));
    }

    /// <summary>Hazır köşe: alan açılır ve çerçeve o köşeye gelir.</summary>
    private void OnExtraPreset(object sender, RoutedEventArgs e)
    {
        if (loading || area == 0 || sender is not Button { Tag: string tag }) return;
        var slot = area;
        var region = Enum.Parse<ExtraAreaPreset>(tag).Region();
        loading = true;
        UseArea.IsChecked = true;
        loading = false;
        Region.IsEnabled = true;
        Region.ShowRegion(region);
        Update(s => s.WithExtraRegion(slot, region));
    }

    private void OnExtraTarget(object sender, RoutedEventArgs e)
    {
        if (loading || area == 0 || sender is not RadioButton { Tag: string tag }) return;
        var slot = area;
        var target = Enum.Parse<ResultTarget>(tag);
        Update(s => s.WithExtraTarget(slot, target));
    }

    private void OnFreeTarget(object sender, RoutedEventArgs e)
    {
        if (loading || sender is not RadioButton { Tag: string tag }) return;
        var target = Enum.Parse<ResultTarget>(tag);
        Update(s => s with { FreeAreaTarget = target });
    }

    // Oyuna kayıtlı alanlar -------------------------------------------------------------------------------------------

    /// <summary>
    /// Alanlar oynanan oyuna kayıtlıysa hangi oyunun olduğu (kaydedilmemiş değişiklik varsa "Profile kaydet"); değilse o oyuna
    /// kaydetme; oyun bilinmiyorsa ne zaman kaydedilebileceği.
    /// </summary>
    private void ShowProfile()
    {
        var active = controller.AreaProfileGame;
        var target = controller.AreaProfileTarget;
        var unsaved = controller.AreaProfileUnsaved;
        ProfileText.Text = active is not null ? $"Bu alanlar {active} için kayıtlı."
            : target is not null ? "Bunlar genel alanların."
            : "Oynanan oyun tanınınca alanlar o oyuna kaydedilebilir.";
        ProfileHint.Text = active is not null
            ? unsaved ? "Değişikliklerin henüz kaydedilmedi; okuma durunca kaybolur." : "Bu oyunu her oynadığında kendiliğinden gelir."
            : target is not null ? $"{target} için kaydedersen o oyunu oynadığında kendiliğinden gelir."
            : "Okuma başlayıp oyun tanınınca burada kaydedebilirsin.";
        ProfileSave.Content = active is not null ? "Profile kaydet" : target is not null ? $"{target} için kaydet" : "";
        ProfileSave.Visibility = target is not null && (active is null || unsaved) ? Visibility.Visible : Visibility.Collapsed;
        ProfileDelete.Visibility = active is not null ? Visibility.Visible : Visibility.Collapsed;
        ProfileButtons.Visibility = ProfileSave.Visibility == Visibility.Visible || active is not null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSaveProfile(object sender, RoutedEventArgs e) => controller.SaveAreaProfile();

    private void OnDeleteProfile(object sender, RoutedEventArgs e)
    {
        if (controller.AreaProfileGame is not { } game) return;
        if (MessageBox.Show(Window.GetWindow(this)!, $"{game} için kayıtlı alanlar silinsin mi?", "Profili sil", MessageBoxButton.YesNo,
                            MessageBoxImage.Question) == MessageBoxResult.Yes)
            controller.DeleteAreaProfile();
    }

    // Kısayollar ------------------------------------------------------------------------------------------------------

    private void OnShortcuts(object sender, RoutedEventArgs e) => openShortcuts();

    private string Keys(HotkeyAction action) => HotkeyText.Keys(controller.Settings, action) ?? "kısayol yok";

    /// <summary>Kısayolların geçtiği metinler kullanıcının seçtiği tuşları gösterir.</summary>
    private void ShowShortcutTexts()
    {
        RefreshButton.Content = $"Görüntüyü yenile ({Keys(HotkeyAction.Snapshot)})";
        ScreenTitle.Text = $"Ekranı çevir ({Keys(HotkeyAction.Screen)})";
        FreeTitle.Text = $"Serbest alan ({Keys(HotkeyAction.FreeArea)})";
        PauseHint.Text = HotkeyText.Keys(controller.Settings, HotkeyAction.PauseSubtitles) is { } pause
            ? $"{pause}: canlı altyazı çevirisini duraklatır ya da sürdürür; alan çevirirken işe yarar."
            : "Altyazıyı duraklatmak için kısayol yok.";
        ShowAreaHint();
    }

    /// <summary>Altında ne yapılacağı: altyazı alanında nasıl çizileceği, ek alanda hangi tuşla okunacağı.</summary>
    private void ShowAreaHint()
    {
        if (area == 0)
        {
            AreaHint.Text = controller.Settings.KeepAreaCentered
                ? "Resmin üstünde sürükleyerek çiz; kenardan tutup boyutlandır (ortada kalır), içinden tutup taşı."
                : "Resmin üstünde sürükleyerek çiz; kenardan tutup boyutlandır, içinden tutup taşı.";
            return;
        }
        var action = area switch { 1 => HotkeyAction.ExtraRegion1, 2 => HotkeyAction.ExtraRegion2, _ => HotkeyAction.ExtraRegion3 };
        AreaHint.Text = HotkeyText.Keys(controller.Settings, action) is { } keys
            ? $"Oynarken {keys} ile bu alan bir kez okunup çevrilir; ViceDub arka plandayken de çalışır."
            : "Bu alanın kısayolu yok; Ayarlar › Kısayollar'dan atayabilirsin.";
    }
}
