// SPDX-License-Identifier: AGPL-3.0-only

using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CouchSubs.Core;
using CouchSubs.Core.Dubbing;
using CouchSubs.Shell;
using ViceDub.App.Controls;

namespace ViceDub.App.Views;

/// <summary>
/// ViceDub'ın Kadro sayfası (taslak b3): üstte ana karakter kartları (ses örneği, dinle, sesi değiştir), altta yan karakter
/// tablosu (ses, cinsiyet, replik sayısı, dinle, sil), sağda kurallar ve boştaki sesler. Değişiklikler hemen kalıcıdır.
/// </summary>
public partial class CastPage : UserControl
{
    private readonly AppController controller;
    private bool pending;

    public CastPage(AppController controller)
    {
        this.controller = controller;
        InitializeComponent();
        Show();
        Loaded += (_, _) => controller.PropertyChanged += OnChanged;
        Unloaded += (_, _) => controller.PropertyChanged -= OnChanged;
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(AppController.Settings) or nameof(AppController.History)) || pending) return;
        pending = true;
        Dispatcher.BeginInvoke(async () =>
        {
            await Task.Delay(400);
            pending = false;
            Show();
        });
    }

    private static string Display(string key) => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(key.ToLowerInvariant());

    private void Show()
    {
        NamedOnly.IsChecked = controller.Settings.Dubbing.OnlyNamedSpeakers;
        Leads.Children.Clear();
        Rows.Children.Clear();
        Pool.Children.Clear();
        // Yerel motor seçiliyken (ses sunucusu henüz kurulmamış olsa da) kayıtlı kadro gösterilir.
        var named = controller.ActiveNamedCast ?? (controller.Settings.Dubbing.Engine == DubbingEngine.Local ? controller.Settings.Dubbing.LocalCast : null);
        if (named is not { } cast)
        {
            Summary.Text = "Karakter sesleri yalnız OmniVoice ya da Google ses motoruyla seçilebilir (Ayarlar › Dublaj).";
            return;
        }
        // Son 200 replikte kim kaç kez konuştu, son sözü ne.
        var spoken = new Dictionary<string, (int Count, string Last)>(StringComparer.Ordinal);
        foreach (var entry in controller.History)
            if (SpeakerPrefix.Parse(entry.Translation) is { } line && SpeakerPrefix.Parse(entry.Source) is { } source)
            {
                var key = VoiceCast.Key(source.Name);
                spoken[key] = spoken.TryGetValue(key, out var seen) ? (seen.Count + 1, seen.Last) : (1, line.Body);
            }

        var leads = cast.MainCharacterKeys.ToList();
        var assigned = cast.AssignedVoices;
        var sides = assigned.Keys.Where(k => !leads.Contains(k)).ToList();
        Summary.Text = $"GTA 6 · {leads.Count} ana karakter, {sides.Count} yan karakter · her karakterin sesi bu oyunda sabit kalır";

        foreach (var key in leads)
            Leads.Children.Add(LeadCard(cast, key, assigned.TryGetValue(key, out var voice) ? cast.Find(voice) : null,
                spoken.TryGetValue(key, out var said) ? said : (0, "")));

        var query = Search.Text.Trim();
        foreach (var key in sides.Where(k => query.Length == 0 || k.Contains(query, StringComparison.OrdinalIgnoreCase))
                     .OrderByDescending(k => spoken.TryGetValue(k, out var s) ? s.Count : 0).ThenBy(k => k, StringComparer.Ordinal))
            Rows.Children.Add(SideRow(cast, key, cast.Find(assigned[key]), spoken.TryGetValue(key, out var said) ? said.Count : 0));

        var used = assigned.Values.ToHashSet(StringComparer.Ordinal);
        var free = cast.Voices.Where(v => !v.Reserved && !used.Contains(v.Name)).ToList();
        PoolCount.Text = $"{cast.Voices.Count(v => !v.Reserved)} sesten {free.Count}'i boşta";
        foreach (var voice in free)
        {
            var chip = new Button { Content = voice.Title ?? voice.Name, Style = (Style)FindResource("YGhostButton"), Height = 28, FontSize = 12, FontWeight = FontWeights.Normal,
                Padding = new Thickness(9, 0, 9, 0), Margin = new Thickness(0, 0, 6, 6), ToolTip = voice.Label };
            chip.Click += (_, _) => _ = controller.PreviewNamedVoiceAsync(voice.Name);
            Pool.Children.Add(chip);
        }
    }

    private FrameworkElement LeadCard(INamedVoiceCast cast, string key, NamedVoice? voice, (int Count, string Last) said)
    {
        var name = Display(key);
        var color = SpeakerColors.For(name);
        Color Mix(Color c, double t, Color to) => Color.FromRgb((byte)(c.R + (to.R - c.R) * t), (byte)(c.G + (to.G - c.G) * t), (byte)(c.B + (to.B - c.B) * t));
        var band = new Border
        {
            Height = 58, CornerRadius = new CornerRadius(15, 15, 0, 0),
            Background = new LinearGradientBrush(Mix(color, 0.55, Colors.Black), Mix(color, 0.45, Colors.White), new Point(0, 0), new Point(1, 1)),
        };
        var role = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 12, 14, 0), CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(Color.FromArgb(0x80, 0x08, 0x04, 0x10)), Padding = new Thickness(8, 3, 8, 3),
            Child = new TextBlock { Text = "ANA KARAKTER", FontFamily = (FontFamily)FindResource("YDisplay"), FontStretch = FontStretches.Condensed, FontWeight = FontWeights.Bold, FontSize = 10.5, Foreground = Brushes.White },
        };
        var portrait = new Border
        {
            Width = 60, Height = 60, CornerRadius = new CornerRadius(19), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(18, 26, 0, 0), BorderThickness = new Thickness(4), BorderBrush = (Brush)FindResource("YBg1"),
            Background = new LinearGradientBrush(Mix(color, 0.4, Colors.White), Mix(color, 0.15, Colors.Black), new Point(0, 0), new Point(1, 1)),
            Child = new TextBlock { Text = name[..1], FontFamily = (FontFamily)FindResource("YDisplay"), FontWeight = FontWeights.Bold, FontSize = 26, Foreground = new SolidColorBrush(Color.FromRgb(0x0D, 0x07, 0x18)),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };

        var body = new StackPanel { Margin = new Thickness(18, 34, 18, 14) };
        body.Children.Add(new TextBlock { Text = name, FontFamily = (FontFamily)FindResource("YDisplay"), FontStretch = FontStretches.SemiCondensed, FontWeight = FontWeights.Bold, FontSize = 21, Foreground = (Brush)FindResource("YText") });
        var tags = new WrapPanel { Margin = new Thickness(0, 6, 0, 8) };
        foreach (var tag in (voice?.Style ?? "ses atanmadı").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            tags.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(12), BorderBrush = (Brush)FindResource("YLine2"), BorderThickness = new Thickness(1), Padding = new Thickness(9, 3, 9, 4), Margin = new Thickness(0, 0, 6, 4),
                Child = new TextBlock { Text = CultureInfo.GetCultureInfo("tr-TR").TextInfo.ToTitleCase(tag), FontSize = 12, Foreground = (Brush)FindResource("YMuted") },
            });
        body.Children.Add(tags);
        var quote = new Border
        {
            CornerRadius = new CornerRadius(10), Background = (Brush)FindResource("YBg2"), BorderBrush = (Brush)FindResource("YLine"), BorderThickness = new Thickness(1), Padding = new Thickness(11, 8, 11, 8),
            Child = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = voice?.Reference is { Length: > 0 } reference ? $"\"{SpeechNames.WithoutSoundTags(reference)}\"" : "Bu ses örnek cümlesiz tasarlandı.",
                        Style = (Style)FindResource("YBody"), FontSize = 13, Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xDC, 0xEF)) },
                    new TextBlock { Text = voice is null ? "" : $"Ses örneği · tohum {voice.Seed} · {voice.Title ?? voice.Name}", Style = (Style)FindResource("YRowHint"), FontSize = 11.5, Margin = new Thickness(0, 5, 0, 0) },
                },
            },
        };
        body.Children.Add(quote);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        var play = new Button { Style = (Style)FindResource("YButtonBase"), Background = new SolidColorBrush(color), BorderBrush = Brushes.Transparent, Width = 36, Height = 36, Padding = new Thickness(0),
            Content = new LineIcon { Data = (Geometry)FindResource("IconPlay"), Size = 14, Filled = true, Foreground = new SolidColorBrush(Color.FromRgb(0x0D, 0x07, 0x18)) }, ToolTip = "Dinle" };
        play.Click += (_, _) => { if (voice is not null) _ = controller.PreviewNamedVoiceAsync(voice.Name); };
        actions.Children.Add(play);
        var change = new Button { Content = "Sesi değiştir", Style = (Style)FindResource("YGhostButton"), Margin = new Thickness(8, 0, 0, 0), FontWeight = FontWeights.Normal, FontSize = 13 };
        change.Click += (_, _) => OpenVoiceMenu(change, cast, name, voice, includeReserved: true);
        actions.Children.Add(change);
        body.Children.Add(actions);
        var stat = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var last = new TextBlock { Text = said.Count > 0 ? $"son: \"{said.Last}\"" : "henüz konuşmadı", Style = (Style)FindResource("YRowHint"), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 220, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(last, Dock.Right);
        stat.Children.Add(last);
        stat.Children.Add(new TextBlock { Text = $"son 200 replikte {said.Count}", Style = (Style)FindResource("YRowHint") });
        body.Children.Add(stat);

        var grid = new Grid();
        grid.Children.Add(new StackPanel { Children = { band, body } });
        grid.Children.Add(role);
        grid.Children.Add(portrait);
        return new Border
        {
            Child = grid, CornerRadius = new CornerRadius(16), BorderBrush = (Brush)FindResource("YLine"), BorderThickness = new Thickness(1), Background = (Brush)FindResource("YBg1"),
            Margin = new Thickness(0, 0, 14, 0), ClipToBounds = true,
        };
    }

    private FrameworkElement SideRow(INamedVoiceCast cast, string key, NamedVoice? voice, int count)
    {
        var name = Display(key);
        var grid = new Grid { Margin = new Thickness(16, 5, 16, 5) };
        foreach (var width in new[] { new GridLength(2, GridUnitType.Star), new GridLength(1.6, GridUnitType.Star), new GridLength(132), new GridLength(64), new GridLength(72) })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });

        var color = SpeakerColors.For(name);
        var who = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        who.Children.Add(new Border
        {
            Width = 26, Height = 26, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(color), Margin = new Thickness(0, 0, 10, 0),
            Child = new TextBlock { Text = name[..1], FontFamily = (FontFamily)FindResource("YDisplay"), FontWeight = FontWeights.Bold, FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0x0D, 0x07, 0x18)),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        });
        who.Children.Add(new TextBlock { Text = name, Style = (Style)FindResource("YBody"), FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        grid.Children.Add(who);

        var voiceButton = new Button { Style = (Style)FindResource("YLinkButton"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)FindResource("YText"),
            Content = new TextBlock { Inlines = { new System.Windows.Documents.Run(voice?.Title ?? voice?.Name ?? "—"), new System.Windows.Documents.Run(voice is null ? "" : $" · {voice.Style}") { Foreground = (Brush)FindResource("YDim") } },
                FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis }, ToolTip = "Sesi değiştir" };
        voiceButton.Click += (_, _) => OpenVoiceMenu(voiceButton, cast, name, voice, includeReserved: false);
        Grid.SetColumn(voiceButton, 1);
        grid.Children.Add(voiceButton);

        var known = cast.KnowsGender(key);
        var genders = new Border { Style = (Style)FindResource("YSegBox"), Padding = new Thickness(2), VerticalAlignment = VerticalAlignment.Center };
        var segs = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (label, gender) in new[] { ("kadın", VoiceGender.Female), ("erkek", VoiceGender.Male) })
        {
            var seg = new RadioButton { Content = label, Style = (Style)FindResource("YSeg"), GroupName = "g-" + key, Padding = new Thickness(9, 3, 9, 4), FontSize = 12,
                IsChecked = voice?.Gender == gender, ToolTip = known ? "Cinsiyet kesin" : "Addan tahmin; tıklayıp kesinleştir" };
            seg.Click += (_, _) => controller.SetNamedGender(name, gender);
            segs.Children.Add(seg);
        }
        genders.Child = segs;
        if (!known) genders.BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0x95, 0x48));
        Grid.SetColumn(genders, 2);
        grid.Children.Add(genders);

        var replies = new TextBlock { Text = count.ToString(), FontFamily = (FontFamily)FindResource("YMono"), FontSize = 12.5, Foreground = (Brush)FindResource("YMuted"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(replies, 3);
        grid.Children.Add(replies);

        var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var play = new Button { Style = (Style)FindResource("YIconButton"), Content = new LineIcon { Data = (Geometry)FindResource("IconPlay"), Size = 11, Filled = true }, ToolTip = "Dinle", BorderBrush = (Brush)FindResource("YLine2"), BorderThickness = new Thickness(1) };
        play.Click += (_, _) => { if (voice is not null) _ = controller.PreviewNamedVoiceAsync(voice.Name); };
        var forget = new Button { Style = (Style)FindResource("YIconButton"), Content = new LineIcon { Data = (Geometry)FindResource("IconClose"), Size = 12 }, ToolTip = "Listeden sil (yanlış okunmuş ad)", Margin = new Thickness(6, 0, 0, 0) };
        forget.Click += (_, _) => controller.ForgetNamedCharacter(name);
        tools.Children.Add(play);
        tools.Children.Add(forget);
        Grid.SetColumn(tools, 4);
        grid.Children.Add(tools);

        var row = new Border { Child = grid, BorderBrush = (Brush)FindResource("YLine"), BorderThickness = new Thickness(0, 1, 0, 0), Background = Brushes.Transparent };
        row.MouseEnter += (_, _) => row.Background = new SolidColorBrush(Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF));
        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
        return row;
    }

    /// <summary>Ses seçim menüsü: önce karakterin cinsiyetindeki sesler; ana karakterlere ayrılmış sesler yalnız ana karakterde.</summary>
    private void OpenVoiceMenu(FrameworkElement anchor, INamedVoiceCast cast, string name, NamedVoice? current, bool includeReserved)
    {
        var menu = new ContextMenu { Style = (Style)FindResource("YMenu"), PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        var gender = current?.Gender;
        foreach (var voice in cast.Voices.Where(v => includeReserved || !v.Reserved || v.Name == current?.Name)
                     .OrderBy(v => v.Gender == gender ? 0 : 1).ThenBy(v => v.Reserved ? 0 : 1))
        {
            var item = new MenuItem { Header = voice.Label, Style = (Style)FindResource("YMenuItem"), IsChecked = voice.Name == current?.Name };
            item.Click += (_, _) =>
            {
                controller.AssignNamedVoice(voice.Name, name);
                _ = controller.PreviewNamedVoiceAsync(voice.Name);
            };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void OnNamedOnly(object sender, RoutedEventArgs e) => controller.SetOnlyNamedSpeakers(NamedOnly.IsChecked == true);

    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Show();
    }

    private void OnAddTyping(object sender, TextChangedEventArgs e) => AddHint.Visibility = AddName.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void OnAddKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) OnAdd(sender, e);
    }

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        var name = AddName.Text.Trim();
        if (name.Length == 0) { AddName.Focus(); return; }
        controller.AddNamedCharacter(name);
        AddName.Clear();
    }
}
