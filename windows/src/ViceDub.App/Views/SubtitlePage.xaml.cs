// SPDX-License-Identifier: AGPL-3.0-only

using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using CouchSubs.Core;
using CouchSubs.Shell;

namespace ViceDub.App.Views;

/// <summary>
/// ViceDub'ın Altyazı görünümü sayfası (taslak b5): solda ekranın gerçek oranlı önizlemesi (oyunun İngilizce altyazısı ve
/// Türkçe kutu, oyun üstü penceredeki ölçülerle), altta hazır görünümler, sağda ayarlar. Değişiklik hemen oyuna yansır.
/// </summary>
public partial class SubtitlePage : UserControl
{
    private readonly AppController controller;
    private bool loading;

    /// <summary>Önizlemedeki ekranın yüksekliği (birim): oyun üstü pencere yazıyı ekran yüksekliği/1080 ile ölçekler.</summary>
    private const double ScreenScale = 864.0 / 1080;

    private sealed record Preset(string Name, string Hint, SubtitleStyle Style, bool Names);

    private static readonly Preset[] PresetList =
    [
        new("ViceDub", "önerilen", new SubtitleStyle(FontSize: 37, Placement: SubtitlePlacement.Cover, Background: 61, BackgroundShape: SubtitleBackgroundShape.Fit), true),
        new("Sinema", "tam bant", new SubtitleStyle(FontSize: 37, Placement: SubtitlePlacement.Cover, Background: 88, BackgroundShape: SubtitleBackgroundShape.Band), true),
        new("Sade", "arka plansız", new SubtitleStyle(FontSize: 40, Placement: SubtitlePlacement.Above, Background: 0, TextColor: SubtitleTextColor.Yellow), true),
        new("Büyük yazı", "adsız", new SubtitleStyle(FontSize: 52, Placement: SubtitlePlacement.Cover, Background: 75, Bold: true), false),
    ];

    public SubtitlePage(AppController controller)
    {
        this.controller = controller;
        InitializeComponent();
        foreach (var preset in PresetList) Presets.Children.Add(MakePresetCard(preset));
        saveLater.Tick += (_, _) => { saveLater.Stop(); Save(); };
        Load();
        Loaded += (_, _) => controller.PropertyChanged += OnControllerChanged;
        Unloaded += (_, _) => controller.PropertyChanged -= OnControllerChanged;
    }

    private void OnControllerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppController.Settings)) Load();
    }

    private void Load()
    {
        loading = true;
        try
        {
            var style = controller.Settings.Style;
            SizeSlider.Value = style.FontSize;
            HeightSlider.Value = style.BottomPercent;
            BackgroundSlider.Value = style.Background;
            PlaceCover.IsChecked = style.Placement == SubtitlePlacement.Cover;
            PlaceAbove.IsChecked = style.Placement == SubtitlePlacement.Above;
            PlaceBelow.IsChecked = style.Placement == SubtitlePlacement.Below;
            PlaceFixed.IsChecked = style.Placement == SubtitlePlacement.Fixed;
            ShapeFit.IsChecked = style.BackgroundShape == SubtitleBackgroundShape.Fit;
            ShapeBand.IsChecked = style.BackgroundShape == SubtitleBackgroundShape.Band;
            ColorWhite.IsChecked = style.TextColor == SubtitleTextColor.White;
            ColorYellow.IsChecked = style.TextColor == SubtitleTextColor.Yellow;
            Names.IsChecked = controller.Settings.ShowSpeakerNames;
            Stack.IsChecked = style.StackPrevious;
            BoldText.IsChecked = style.Bold;
        }
        finally
        {
            loading = false;
        }
        ShowPreview();
    }

    private SubtitleStyle Current() => new(
        FontSize: (int)Math.Round(SizeSlider.Value),
        BottomPercent: (int)Math.Round(HeightSlider.Value),
        Placement: PlaceAbove.IsChecked == true ? SubtitlePlacement.Above : PlaceBelow.IsChecked == true ? SubtitlePlacement.Below
            : PlaceFixed.IsChecked == true ? SubtitlePlacement.Fixed : SubtitlePlacement.Cover,
        Background: (int)Math.Round(BackgroundSlider.Value),
        Bold: BoldText.IsChecked == true,
        TextColor: ColorYellow.IsChecked == true ? SubtitleTextColor.Yellow : SubtitleTextColor.White,
        DisplayMode: controller.Settings.Style.DisplayMode,
        StackPrevious: Stack.IsChecked == true,
        BackgroundShape: ShapeBand.IsChecked == true ? SubtitleBackgroundShape.Band : SubtitleBackgroundShape.Fit);

    private void Save()
    {
        if (loading) return;
        var style = Current();
        var names = Names.IsChecked == true;
        if (style != controller.Settings.Style || names != controller.Settings.ShowSpeakerNames)
            controller.Settings = controller.Settings with { Style = style, ShowSpeakerNames = names };
    }

    /// <summary>Kaydırıcı sürüklenirken her adımda kaydedilmez (her kayıt okuma hattını yeniden kurar); bırakınca bir kez.</summary>
    private readonly System.Windows.Threading.DispatcherTimer saveLater = new() { Interval = TimeSpan.FromMilliseconds(450) };

    private void OnStyleSlider(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (BoldText is null) return; // InitializeComponent sürerken denetimlerin hepsi henüz yok
        ShowPreview();
        if (loading) return;
        saveLater.Stop();
        saveLater.Start();
    }

    private void OnStyleChoice(object sender, RoutedEventArgs e)
    {
        ShowPreview();
        Save();
    }

    private void OnAdjust(object sender, RoutedEventArgs e) => controller.OverlayAdjusting = true;

    private void OnReset(object sender, RoutedEventArgs e) => Apply(PresetList[0]);

    private void Apply(Preset preset) =>
        controller.Settings = controller.Settings with { Style = preset.Style with { DisplayMode = controller.Settings.Style.DisplayMode }, ShowSpeakerNames = preset.Names };

    /// <summary>Önizlemeyi denetimlerdeki değerlere göre çizer (oyun üstü penceredeki ölçü ve renklerle).</summary>
    private void ShowPreview()
    {
        if (BoldText is null) return; // InitializeComponent sürerken denetimlerin hepsi henüz yok
        var style = Current();
        var names = Names.IsChecked == true;
        SizeValue.Text = $"{style.FontSize} px";
        HeightValue.Text = $"%{style.BottomPercent}";
        BackgroundValue.Text = $"%{style.Background}";
        HeightRow.Visibility = style.Placement == SubtitlePlacement.Fixed ? Visibility.Visible : Visibility.Collapsed;
        PlaceHint.Text = style.Placement switch
        {
            SubtitlePlacement.Cover => "Türkçe, oyunun İngilizce altyazısının üstüne gelir ve onu örter.",
            SubtitlePlacement.Above => "Türkçe, İngilizce altyazının hemen üstünde durur; ikisi birlikte görünür.",
            SubtitlePlacement.Below => "Türkçe, İngilizce altyazının hemen altında durur.",
            _ => "Türkçe, ekranın altından seçtiğin uzaklıkta sabit durur.",
        };

        var size = OverlayPlacement.FontSize(style.FontSize) * ScreenScale;
        var color = style.TextColor == SubtitleTextColor.Yellow ? new SolidColorBrush(Color.FromRgb(0xFF, 0xE1, 0x35)) : Brushes.White;
        Fill(SubLine, names ? "Lucia: " : null, "Bu çöplükte birinde mutlaka hap vardır.", size, color, style.Bold);
        SubPrevious.Visibility = style.StackPrevious ? Visibility.Visible : Visibility.Collapsed;
        Fill(SubPrevious, names ? "Jason: " : null, "Sen bul, ben yutarım bebeğim.", size * 0.8, color, style.Bold);

        var alpha = (byte)Math.Round(Math.Clamp(style.Background, 0, 100) / 100.0 * 255);
        SubBox.Background = new SolidColorBrush(Color.FromArgb(alpha, 0x06, 0x03, 0x10));
        var band = style.BackgroundShape == SubtitleBackgroundShape.Band;
        SubBox.CornerRadius = new CornerRadius(band ? 0 : 10 * ScreenScale);
        SubBox.HorizontalAlignment = band ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
        SubBox.MaxWidth = band ? double.PositiveInfinity : 1180;

        // Oyunun kendi altyazısı alttan 92 birim yukarıda; Türkçe kutu yerleşime göre ona göre konur.
        var gameBottom = GameLine.Margin.Bottom;
        var lineHeight = size * 1.35;
        SubBox.Margin = style.Placement switch
        {
            SubtitlePlacement.Above => new Thickness(0, 0, 0, gameBottom + 52),
            SubtitlePlacement.Below => new Thickness(0, 0, 0, Math.Max(4, gameBottom - lineHeight - 30)),
            SubtitlePlacement.Fixed => new Thickness(0, 0, 0, Screen.Height * style.BottomPercent / 100.0),
            _ => new Thickness(0, 0, 0, Math.Max(4, gameBottom - (lineHeight - 40) / 2 - 10)),
        };
    }

    private static void Fill(TextBlock block, string? speaker, string body, double size, Brush color, bool bold)
    {
        block.Inlines.Clear();
        block.FontSize = size;
        block.LineHeight = size * 1.3;
        block.FontWeight = bold ? FontWeights.Bold : FontWeights.SemiBold;
        block.Foreground = color;
        block.Effect = new DropShadowEffect { Color = Colors.Black, ShadowDepth = 2, BlurRadius = 4, Opacity = 1, Direction = 270 };
        if (speaker is not null)
            block.Inlines.Add(new Run(speaker) { Foreground = Controls.SpeakerColors.Brush(speaker.TrimEnd(':', ' ')), FontWeight = FontWeights.Bold });
        block.Inlines.Add(new Run(body));
    }

    private FrameworkElement MakePresetCard(Preset preset)
    {
        var sample = new Border
        {
            Height = 92, CornerRadius = new CornerRadius(8), ClipToBounds = true,
            Background = new LinearGradientBrush(new GradientStopCollection
            {
                new(Color.FromRgb(0x1C, 0x0D, 0x33), 0), new(Color.FromRgb(0x7A, 0x27, 0x58), 0.6), new(Color.FromRgb(0xFF, 0x9A, 0x5A), 0.8),
                new(Color.FromRgb(0x1A, 0x0B, 0x25), 0.81),
            }, 90),
        };
        var band = preset.Style.BackgroundShape == SubtitleBackgroundShape.Band;
        var line = new TextBlock { FontSize = preset.Style.FontSize / 3.2, FontWeight = preset.Style.Bold ? FontWeights.Bold : FontWeights.SemiBold, TextAlignment = TextAlignment.Center,
            Foreground = preset.Style.TextColor == SubtitleTextColor.Yellow ? new SolidColorBrush(Color.FromRgb(0xFF, 0xE1, 0x35)) : Brushes.White };
        if (preset.Names) line.Inlines.Add(new Run("Lucia: ") { Foreground = Controls.SpeakerColors.Brush("Lucia"), FontWeight = FontWeights.Bold });
        line.Inlines.Add(new Run("Bu çöplükte…"));
        if (preset.Style.Background == 0) line.Effect = new DropShadowEffect { ShadowDepth = 1, BlurRadius = 4, Opacity = 1 };
        sample.Child = new Border
        {
            Child = line, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(band ? 0 : 0, 0, band ? 0 : 0, 10), Padding = new Thickness(8, 3, 8, 3),
            HorizontalAlignment = band ? HorizontalAlignment.Stretch : HorizontalAlignment.Center, CornerRadius = new CornerRadius(band ? 0 : 4),
            Background = new SolidColorBrush(Color.FromArgb((byte)(preset.Style.Background * 2.55), 0x06, 0x03, 0x10)),
        };
        var title = new DockPanel { Margin = new Thickness(4, 8, 4, 0) };
        var hint = new TextBlock { Text = preset.Hint, Style = (Style)FindResource("YRowHint"), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(hint, Dock.Right);
        title.Children.Add(hint);
        title.Children.Add(new TextBlock { Text = preset.Name, Style = (Style)FindResource("YRowTitle") });
        var card = new Border
        {
            Background = (Brush)FindResource("YBg1"), BorderBrush = (Brush)FindResource("YLine2"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(8), Margin = new Thickness(0, 0, 12, 0), Cursor = System.Windows.Input.Cursors.Hand,
            Child = new StackPanel { Children = { sample, title } },
        };
        card.MouseEnter += (_, _) => card.BorderBrush = (Brush)FindResource("YPink");
        card.MouseLeave += (_, _) => card.BorderBrush = (Brush)FindResource("YLine2");
        card.MouseLeftButtonUp += (_, _) => Apply(preset);
        return card;
    }
}
