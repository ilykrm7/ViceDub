// SPDX-License-Identifier: AGPL-3.0-only

using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CouchSubs.Core;
using CouchSubs.Shell;
using ViceDub.App.Controls;
using ViceDub.App.Services;

namespace ViceDub.App.Views;

/// <summary>
/// ViceDub'ın Geçmiş sayfası (taslak b6): replikler sahne sahne (45 sn'den uzun ara yeni sahne), konuşana göre süzme, arama;
/// sağda seçili replik ve çeviri düzeltme. Düzeltme <see cref="AppController.SaveCorrection"/> ile kalıcıdır: aynı cümle
/// oyunda bir daha bu Türkçeyle gösterilir ve seslendirilir.
/// </summary>
public partial class HistoryPage : UserControl
{
    private readonly AppController controller;
    private readonly SessionStats stats;
    private string filter = "";
    private SubtitleHistory.Entry? selected;
    private bool pending;

    public HistoryPage(AppController controller, SessionStats stats)
    {
        this.controller = controller;
        this.stats = stats;
        InitializeComponent();
        Show();
        Loaded += (_, _) => controller.PropertyChanged += OnChanged;
        Unloaded += (_, _) => controller.PropertyChanged -= OnChanged;
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(AppController.History) or nameof(AppController.Corrections)) || pending) return;
        // Hızlı konuşmada her satırda yeniden çizmesin: yarım saniyede bir.
        pending = true;
        Dispatcher.BeginInvoke(async () =>
        {
            await Task.Delay(500);
            pending = false;
            Show();
        });
    }

    private sealed record Line(SubtitleHistory.Entry Entry, string? Speaker, string English, string Turkish, string? Corrected);

    private Line Describe(SubtitleHistory.Entry entry)
    {
        var source = SpeakerPrefix.Parse(entry.Source);
        var translation = SpeakerPrefix.Parse(entry.Translation);
        var english = source?.Body ?? entry.Source;
        var turkish = source is not null && translation is not null ? translation.Body : entry.Translation;
        return new Line(entry, source?.Name, english, turkish, controller.Corrections.TryGet(english, out var fixedText) ? fixedText : null);
    }

    private void Show()
    {
        var all = controller.History.Select(Describe).ToList();
        var today = all.Where(l => l.Entry.Date.ToLocalTime().Date == DateTime.Now.Date).ToList();
        Summary.Text = $"Bugün {today.Count} replik · {controller.Corrections.Count} düzeltme · düzelttiğin çeviri bir daha hep öyle gelir";
        ShowFilters(all);

        var query = Search.Text.Trim();
        var shown = all.Where(l => filter switch
        {
            "" => true,
            "-görev" => l.Speaker is null,
            "-düzeltme" => l.Corrected is not null,
            _ => string.Equals(l.Speaker, filter, StringComparison.OrdinalIgnoreCase),
        }).Where(l => query.Length == 0 || l.English.Contains(query, StringComparison.OrdinalIgnoreCase)
                     || l.Turkish.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                     || (l.Speaker?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();

        Rows.Children.Clear();
        Empty.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        // Geçmiş yeniden eskiye; sahne başlığı 45 sn'den uzun aradan sonra.
        DateTime? previous = null;
        var sceneStart = 0;
        for (var index = 0; index < shown.Count; index++)
        {
            var line = shown[index];
            if (previous is null || previous.Value - line.Entry.Date > TimeSpan.FromSeconds(45))
            {
                sceneStart = Rows.Children.Count;
                var count = 1;
                while (index + count < shown.Count && shown[index + count - 1].Entry.Date - shown[index + count].Entry.Date <= TimeSpan.FromSeconds(45)) count++;
                Rows.Children.Add(SceneHeader(line.Entry.Date.ToLocalTime(), count, sceneStart > 0));
            }
            Rows.Children.Add(MakeRow(line));
            previous = line.Entry.Date;
        }
        if (selected is { } current && all.FirstOrDefault(l => l.Entry.Id == current.Id) is { } still) ShowDetail(still);
    }

    private void ShowFilters(List<Line> all)
    {
        Filters.Children.Clear();
        AddChip("Tümü", all.Count, "", null);
        foreach (var group in all.Where(l => l.Speaker is not null).GroupBy(l => l.Speaker!, StringComparer.OrdinalIgnoreCase)
                     .OrderByDescending(g => g.Count()).Take(5))
            AddChip(group.Key, group.Count(), group.Key, SpeakerColors.Brush(group.Key));
        AddChip("Görev yazıları", all.Count(l => l.Speaker is null), "-görev", null);
        AddChip("Düzelttiklerim", all.Count(l => l.Corrected is not null), "-düzeltme", null);
    }

    private void AddChip(string label, int count, string key, Brush? dot)
    {
        var on = string.Equals(filter, key, StringComparison.OrdinalIgnoreCase);
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        if (dot is not null) panel.Children.Add(new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = dot, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(new TextBlock { Text = label, FontSize = 12.5, Foreground = (Brush)FindResource(on ? "YText" : "YMuted"), VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(new TextBlock { Text = count.ToString(), FontFamily = (FontFamily)FindResource("YMono"), FontSize = 11, Foreground = (Brush)FindResource("YDim"), Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        var chip = new Border
        {
            Child = panel, Height = 30, Padding = new Thickness(11, 0, 11, 0), CornerRadius = new CornerRadius(15), Margin = new Thickness(0, 0, 8, 6),
            BorderThickness = new Thickness(1), Cursor = Cursors.Hand,
            BorderBrush = on ? new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0x3E, 0x8E)) : (Brush)FindResource("YLine2"),
            Background = on ? new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0x3E, 0x8E)) : Brushes.Transparent,
        };
        chip.MouseLeftButtonUp += (_, _) => { filter = key; Show(); };
        Filters.Children.Add(chip);
    }

    private FrameworkElement SceneHeader(DateTime at, int count, bool separator)
    {
        var header = new DockPanel { Margin = new Thickness(16, separator ? 4 : 10, 16, 6) };
        var right = new TextBlock { Text = $"{count} replik", Style = (Style)FindResource("YRowHint"), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(right, Dock.Right);
        header.Children.Add(right);
        header.Children.Add(new TextBlock { Text = at.ToString("HH:mm"), FontFamily = (FontFamily)FindResource("YMono"), FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("YPink2") });
        return new Border { Child = header, BorderBrush = (Brush)FindResource("YLine"), BorderThickness = new Thickness(0, separator ? 1 : 0, 0, 0), Padding = new Thickness(0, separator ? 6 : 0, 0, 0) };
    }

    private FrameworkElement MakeRow(Line line)
    {
        var grid = new Grid { Margin = new Thickness(16, 8, 16, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        grid.Children.Add(new TextBlock { Text = line.Entry.Date.ToLocalTime().ToString("HH:mm:ss"), FontFamily = (FontFamily)FindResource("YMono"), FontSize = 12, Foreground = (Brush)FindResource("YDim"), Margin = new Thickness(0, 2, 0, 0) });

        var color = line.Speaker is null ? Color.FromRgb(0x6C, 0x61, 0x86) : SpeakerColors.For(line.Speaker);
        var chip = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 2, 7, 3),
            Background = new SolidColorBrush(Color.FromArgb(0x26, color.R, color.G, color.B)), Margin = new Thickness(0, 1, 8, 0),
            Child = new TextBlock
            {
                Text = line.Speaker?.ToUpperInvariant() ?? "GÖREV", FontFamily = (FontFamily)FindResource("YDisplay"),
                FontStretch = FontStretches.Condensed, FontWeight = FontWeights.Bold, FontSize = 11, Foreground = new SolidColorBrush(color), TextTrimming = TextTrimming.CharacterEllipsis,
            },
        };
        Grid.SetColumn(chip, 1);
        grid.Children.Add(chip);

        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = line.Corrected ?? line.Turkish, Style = (Style)FindResource("YBody"), FontStyle = line.Speaker is null ? FontStyles.Italic : FontStyles.Normal,
            Foreground = (Brush)FindResource(line.Speaker is null ? "YMuted" : "YText") });
        text.Children.Add(new TextBlock { Text = line.English, Style = (Style)FindResource("YSmall"), FontSize = 12, Margin = new Thickness(0, 2, 0, 0) });
        Grid.SetColumn(text, 2);
        grid.Children.Add(text);

        var meta = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(12, 0, 0, 0) };
        if (line.Corrected is not null) meta.Children.Add(Badge("düzeltildi", Color.FromRgb(0x5C, 0xC2, 0xFF)));
        else if (line.Entry.Origin == LineOrigin.Pack) meta.Children.Add(Badge("paket", Color.FromRgb(0x33, 0xDC, 0xCB)));
        else if (line.Speaker is null) meta.Children.Add(Badge("seslendirilmedi", Color.FromRgb(0xA6, 0x98, 0xBE)));
        if (stats.DubbingTimeFor(line.Corrected ?? line.Turkish) is { } ms)
            meta.Children.Add(new TextBlock { Text = $"{ms / 1000.0:0.0} sn", FontFamily = (FontFamily)FindResource("YMono"), FontSize = 11.5, Foreground = (Brush)FindResource("YDim"), Margin = new Thickness(8, 2, 0, 0) });
        Grid.SetColumn(meta, 3);
        grid.Children.Add(meta);

        var isSelected = selected?.Id == line.Entry.Id;
        var row = new Border
        {
            Child = grid, Cursor = Cursors.Hand, BorderBrush = (Brush)FindResource("YLine"), BorderThickness = new Thickness(isSelected ? 3 : 0, 1, 0, 0),
            Background = isSelected ? new SolidColorBrush(Color.FromArgb(0x1C, 0xFF, 0x3E, 0x8E)) : Brushes.Transparent,
        };
        if (isSelected) row.BorderBrush = (Brush)FindResource("YPink");
        row.MouseEnter += (_, _) => { if (selected?.Id != line.Entry.Id) row.Background = new SolidColorBrush(Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF)); };
        row.MouseLeave += (_, _) => { if (selected?.Id != line.Entry.Id) row.Background = Brushes.Transparent; };
        row.MouseLeftButtonUp += (_, _) => { selected = line.Entry; Show(); };
        return row;
    }

    private Border Badge(string text, Color color) => new()
    {
        CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), Padding = new Thickness(6, 1, 6, 2),
        BorderBrush = new SolidColorBrush(Color.FromArgb(0x59, color.R, color.G, color.B)), Background = new SolidColorBrush(Color.FromArgb(0x14, color.R, color.G, color.B)),
        Child = new TextBlock { Text = text.ToUpper(new System.Globalization.CultureInfo("tr-TR")), FontFamily = (FontFamily)FindResource("YDisplay"), FontStretch = FontStretches.Condensed,
            FontWeight = FontWeights.SemiBold, FontSize = 10.5, Foreground = new SolidColorBrush(color) },
    };

    private void ShowDetail(Line line)
    {
        NoSelection.Visibility = Visibility.Collapsed;
        Detail.Visibility = Visibility.Visible;
        DetailTime.Text = line.Entry.Date.ToLocalTime().ToString("HH:mm:ss");
        DetailTurkish.Inlines.Clear();
        if (line.Speaker is not null)
            DetailTurkish.Inlines.Add(new System.Windows.Documents.Run(line.Speaker + ": ") { Foreground = SpeakerColors.Brush(line.Speaker) });
        DetailTurkish.Inlines.Add(new System.Windows.Documents.Run(line.Corrected ?? line.Turkish));
        DetailEnglish.Text = line.English;
        OriginalBox.Visibility = line.Corrected is null ? Visibility.Collapsed : Visibility.Visible;
        OriginalText.Text = line.Turkish;
        DetailSpeaker.Text = line.Speaker ?? "— (görev yazısı)";
        DetailOrigin.Text = line.Corrected is not null ? "senin düzeltmen" : line.Entry.Origin == LineOrigin.Pack ? "oyun paketi" : "çeviri motoru";
        DetailVoice.Text = stats.DubbingTimeFor(line.Corrected ?? line.Turkish) is { } ms ? $"{ms / 1000.0:0.00} sn" : "—";
        if (!EditBox.IsKeyboardFocused) EditBox.Text = line.Corrected ?? line.Turkish;
        RemoveCorrection.Visibility = line.Corrected is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnSaveCorrection(object sender, RoutedEventArgs e)
    {
        if (selected is null) return;
        var line = Describe(selected);
        var text = EditBox.Text.Trim();
        if (text.Length == 0 || text == (line.Corrected ?? line.Turkish)) return;
        controller.SaveCorrection(line.English, text);
        Keyboard.ClearFocus();
        Show();
    }

    private void OnRemoveCorrection(object sender, RoutedEventArgs e)
    {
        if (selected is null) return;
        controller.SaveCorrection(Describe(selected).English, "");
        Keyboard.ClearFocus();
        Show();
    }

    private void OnEditKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) OnSaveCorrection(sender, e);
    }

    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Show();
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(SubtitleHistory.PlainText(controller.History)); }
        catch (System.Runtime.InteropServices.COMException) { }
    }
}
