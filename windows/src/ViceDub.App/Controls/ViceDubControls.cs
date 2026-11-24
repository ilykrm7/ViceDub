// SPDX-License-Identifier: AGPL-3.0-only

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ViceDub.App.Controls;

/// <summary>
/// Harf aralıklı başlık ("CANLI ÖNİZLEME"): WPF'te harf aralığı ayarı yok; harflerin arasına ince boşluk konur.
/// Kullanım: <c>controls:Track.Text="Konuşma akışı"</c> (büyük harfe Türkçe kurala göre çevrilir).
/// </summary>
public static class Track
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(Track), new PropertyMetadata(null, (target, e) =>
        {
            if (target is TextBlock block) block.Text = Spaced(e.NewValue as string ?? "");
        }));

    public static void SetText(DependencyObject target, string value) => target.SetValue(TextProperty, value);
    public static string GetText(DependencyObject target) => (string)target.GetValue(TextProperty);

    public static string Spaced(string text) =>
        string.Join(" ", text.ToUpper(System.Globalization.CultureInfo.GetCultureInfo("tr-TR")).Select(c => c == ' ' ? " " : c.ToString()));
}

/// <summary>
/// Çizgi simge: 24 birimlik kutuda çizilmiş yol, <see cref="Size"/> boyuna ölçeklenir; rengi kapsayıcının yazı rengidir
/// (raydaki seçili düğme beyaz, ötekiler soluk).
/// </summary>
public sealed class LineIcon : FrameworkElement
{
    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(nameof(Data), typeof(Geometry), typeof(LineIcon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(nameof(Size), typeof(double), typeof(LineIcon),
        new FrameworkPropertyMetadata(18.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ForegroundProperty = System.Windows.Documents.TextElement.ForegroundProperty.AddOwner(typeof(LineIcon),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FilledProperty = DependencyProperty.Register(nameof(Filled), typeof(bool), typeof(LineIcon),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public Geometry? Data { get => (Geometry?)GetValue(DataProperty); set => SetValue(DataProperty, value); }
    public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    /// <summary>Dolu simge (oynat üçgeni gibi): çizgi yerine içi boyanır.</summary>
    public bool Filled { get => (bool)GetValue(FilledProperty); set => SetValue(FilledProperty, value); }

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    protected override void OnRender(DrawingContext context)
    {
        if (Data is null) return;
        var scale = Size / 24.0;
        context.PushTransform(new ScaleTransform(scale, scale));
        var pen = Filled ? null : new Pen(Foreground, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        context.DrawGeometry(Filled ? Foreground : null, pen, Data);
        context.Pop();
    }
}

/// <summary>Karakterin ses izi: tohumdan üretilen sabit çubuklar (her karakterin izi hep aynı görünür).</summary>
public sealed class VoicePrint : FrameworkElement
{
    public static readonly DependencyProperty SeedProperty = DependencyProperty.Register(nameof(Seed), typeof(int), typeof(VoicePrint),
        new FrameworkPropertyMetadata(1, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty BarsProperty = DependencyProperty.Register(nameof(Bars), typeof(int), typeof(VoicePrint),
        new FrameworkPropertyMetadata(28, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(VoicePrint),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>Çalınan kısım (0-1): o kadar çubuk tam renkli, kalanlar soluk.</summary>
    public static readonly DependencyProperty PlayedProperty = DependencyProperty.Register(nameof(Played), typeof(double), typeof(VoicePrint),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public int Seed { get => (int)GetValue(SeedProperty); set => SetValue(SeedProperty, value); }
    public int Bars { get => (int)GetValue(BarsProperty); set => SetValue(BarsProperty, value); }
    public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public double Played { get => (double)GetValue(PlayedProperty); set => SetValue(PlayedProperty, value); }

    protected override void OnRender(DrawingContext context)
    {
        var count = Math.Max(4, Bars);
        var slot = ActualWidth / count;
        var bar = Math.Max(1.5, slot * 0.55);
        long state = Math.Abs(Seed) + 1;
        double Next() => (state = (state * 9301 + 49297) % 233280) / 233280.0;
        var faded = Fill.CloneCurrentValue();
        faded.Opacity = 0.35;
        for (var k = 0; k < count; k++)
        {
            var envelope = Math.Pow(Math.Sin(Math.PI * k / (count - 1)), 0.6) * 0.75 + 0.25;
            var height = Math.Max(3, (Next() * 0.7 + 0.3) * envelope * ActualHeight);
            var x = k * slot + (slot - bar) / 2;
            var played = k < Played * count;
            context.DrawRoundedRectangle(played ? Fill : faded, null, new Rect(x, (ActualHeight - height) / 2, bar, height), bar / 2, bar / 2);
        }
    }
}

/// <summary>Küçük çizgi grafik (ses gecikmesi): son değerler, 1 sn kılavuz çizgisi, dolgu.</summary>
public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(nameof(Values), typeof(IReadOnlyList<int>), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(nameof(Stroke), typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(Brushes.HotPink, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<int>? Values { get => (IReadOnlyList<int>?)GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }
    public Brush Stroke { get => (Brush)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }

    protected override void OnRender(DrawingContext context)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        var values = Values ?? [];
        var top = Math.Max(2500, values.Count > 0 ? values.Max() * 1.1 : 0);
        double Y(double ms) => height - 4 - (height - 8) * Math.Min(1, ms / top);
        var guide = new Pen(new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)), 1) { DashStyle = new DashStyle([3, 4], 0) };
        context.DrawLine(guide, new Point(0, Y(1000)), new Point(width, Y(1000)));
        var label = new FormattedText("1 sn", System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI Variable Text"), 9, new SolidColorBrush(Color.FromRgb(0x8D, 0x8D, 0x94)), 1.0);
        context.DrawText(label, new Point(width - label.Width - 1, Y(1000) - label.Height - 1));
        if (values.Count < 2) return;
        var step = width / (values.Count - 1);
        var line = new StreamGeometry();
        var area = new StreamGeometry();
        using (var g = line.Open())
        using (var a = area.Open())
        {
            g.BeginFigure(new Point(0, Y(values[0])), false, false);
            a.BeginFigure(new Point(0, height), true, true);
            a.LineTo(new Point(0, Y(values[0])), false, false);
            for (var i = 1; i < values.Count; i++)
            {
                var p = new Point(i * step, Y(values[i]));
                g.LineTo(p, true, true);
                a.LineTo(p, false, false);
            }
            a.LineTo(new Point(width, height), false, false);
        }
        var color = (Stroke as SolidColorBrush)?.Color ?? Colors.HotPink;
        var fill = new LinearGradientBrush(Color.FromArgb(0x55, color.R, color.G, color.B), Color.FromArgb(0, color.R, color.G, color.B), 90);
        context.DrawGeometry(fill, null, area);
        context.DrawGeometry(null, new Pen(Stroke, 1.8) { LineJoin = PenLineJoin.Round }, line);
        context.DrawEllipse(Stroke, null, new Point(width, Y(values[^1])), 3, 3);
    }
}
