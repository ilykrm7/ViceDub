// SPDX-License-Identifier: AGPL-3.0-only

using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using CouchSubs.Core;
using CouchSubs.Core.Dubbing;
using CouchSubs.Shell;

namespace ViceDub.App.Views;

/// <summary>Ayarlardaki Türkçe dublaj bölümü (Mac: DubbingCard.swift). Ses motoru pakette yoksa görünmez.</summary>
public partial class DubbingCard : UserControl
{
    private AppController? controller;
    private bool loading;
    private bool subscribed;

    public DubbingCard()
    {
        InitializeComponent();
        // Kesme işaretli metinler XAML biçimlendirme uzantısına yazılamıyor.
        SetupHint.Text = Localizer.Current["In the game's audio settings, turn the dialogue (voice) volume down; keep music and effects. If the game can show speaker names in subtitles, turn them on: every character then speaks with its own voice."];
        Credits.Text = Localizer.Current["Voices: Pocket TTS Turkish (wite-tech, CC BY 4.0) with Kyutai's pocket-tts. The voices are synthetic, not real people."];
        GoogleKeyLabel.Text = Tr("Google Cloud Text-to-Speech API key (only Text-to-Speech allowed). It is stored encrypted on this computer.",
            "Google Cloud Text-to-Speech API anahtarı (yalnız Text-to-Speech izinli). Bu bilgisayarda şifreli saklanır.");
        GoogleSave.Content = Tr("Save and test", "Kaydet ve dene");
        GoogleRemove.Content = Tr("Remove", "Kaldır");
        // Ayarlardaki bölümler değişince kart görsel ağaçtan çıkıp yeniden girer; abonelik buna göre açılıp kapanır.
        Loaded += (_, _) => Subscribe();
        Unloaded += (_, _) =>
        {
            if (controller is not null && subscribed) controller.PropertyChanged -= OnChanged;
            subscribed = false;
        };
    }

    private void Subscribe()
    {
        if (controller is null || subscribed) return;
        controller.PropertyChanged += OnChanged;
        subscribed = true;
        Refresh();
    }

    internal void Attach(AppController attached)
    {
        controller = attached;
        Visibility = attached.DubbingAvailable ? Visibility.Visible : Visibility.Collapsed;
        Subscribe();
    }

    /// <summary>Fork'un yeni metinleri Mac'in çeviri dosyasında yok: Türkçesi burada.</summary>
    private static string Tr(string english, string turkish) => Localizer.Current.Language == "tr" ? turkish : english;

    private static string Label(DubbingVoice voice) => Localizer.Current[voice switch
    {
        DubbingVoice.Female1 => "Woman 1 (bright)",
        DubbingVoice.Female2 => "Woman 2 (warm)",
        DubbingVoice.Female3 => "Woman 3 (confident)",
        DubbingVoice.Male1 => "Man 1 (calm, deep)",
        DubbingVoice.Male2 => "Man 2 (energetic)",
        _ => "Man 3 (crisp)",
    }];

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppController.Settings) or nameof(AppController.DubbingInstalled)
            or nameof(AppController.DubbingDownloading) or nameof(AppController.DubbingProgress) or nameof(AppController.DubbingError)
            or nameof(AppController.HasGoogleTtsKey) or nameof(AppController.UsesGoogleDubbing) or nameof(AppController.UsesLocalDubbing))
            Refresh();
    }

    private void Refresh()
    {
        if (controller is null) return;
        loading = true;
        var settings = controller.Settings.Dubbing;
        Enabled.IsChecked = settings.Enabled;
        var engines = new[] { controller.LocalDubbingAvailable, controller.GoogleDubbingAvailable, controller.NaturalDubbingAvailable,
                              controller.FastDubbingAvailable }.Count(on => on);
        EnginePanel.Visibility = engines > 1 ? Visibility.Visible : Visibility.Collapsed;
        LocalEngine.Visibility = controller.LocalDubbingAvailable ? Visibility.Visible : Visibility.Collapsed;
        GoogleEngine.Visibility = controller.GoogleDubbingAvailable ? Visibility.Visible : Visibility.Collapsed;
        NaturalEngine.Visibility = controller.NaturalDubbingAvailable ? Visibility.Visible : Visibility.Collapsed;
        FastEngine.Visibility = controller.FastDubbingAvailable ? Visibility.Visible : Visibility.Collapsed;
        var google = controller.UsesGoogleDubbing;
        var local = controller.UsesLocalDubbing;
        var fast = !google && !local && controller.FastDubbingAvailable && settings.Engine == DubbingEngine.Fast;
        (google ? GoogleEngine : local ? LocalEngine : fast ? FastEngine : NaturalEngine).IsChecked = true;
        EngineHint.Text = local
            ? Tr("Local voices (OmniVoice) on this computer's graphics card: free, no internet, a separate designed voice for every character. The first line after starting loads the model (about 10 seconds).",
                 "Bu bilgisayarın ekran kartında yerel sesler (OmniVoice): bedava, internetsiz, her karaktere ayrı tasarlanmış ses. Açılıştan sonraki ilk cümlede model yüklenir (yaklaşık 10 sn).")
            : google
            ? Tr("Google's cloud voices: the most natural Turkish, a separate voice for every character (30 voices). Needs internet and a Google Cloud API key. Spoken lines are saved on disk and never sent twice.",
                 "Google'ın bulut sesleri: en doğal Türkçe, her karaktere ayrı ses (30 ses). İnternet ve Google Cloud API anahtarı gerekir. Söylenen satırlar diske kaydedilir, ikinci kez Google'a gitmez.")
            : Localizer.Current[fast
                ? "Windows' own Turkish voice: speaks at once, nothing to download. Sounds more mechanical."
                : "Natural voices, downloaded once. Each line takes a moment to prepare, so the voice can come a little after the subtitle."];
        Credits.Text = local
            ? Tr("Voices: OmniVoice (k2-fsa) through VoiceStudio's Python environment. The voices are synthetic, not real people.",
                 "Sesler: OmniVoice (k2-fsa), VoiceStudio'nun Python ortamıyla. Sesler yapaydır, gerçek kişiler değil.")
              + (controller.NaturalDubbingAvailable
                  ? Tr(" If a line takes longer than 4 seconds, it is read with the Pocket TTS voice.",
                       " Bir cümle 4 saniyeden uzun sürerse Pocket TTS sesiyle okunur.")
                  : "")
            : google
            ? Tr("Voices: Google Cloud Text-to-Speech, Chirp 3 HD. The voices are synthetic, not real people. The first 1 million characters each month are free.",
                 "Sesler: Google Cloud Text-to-Speech, Chirp 3 HD. Sesler yapaydır, gerçek kişiler değil. Her ay ilk 1 milyon karakter ücretsiz.")
              + (controller.NaturalDubbingAvailable
                  ? Tr(" If Google does not answer within 3 seconds, the line is read with the local Pocket TTS voice.",
                       " Google 3 saniyede yanıt vermezse satır yerel Pocket TTS sesiyle okunur.")
                  : "")
            : Localizer.Current["Voices: Pocket TTS Turkish (wite-tech, CC BY 4.0) with Kyutai's pocket-tts. The voices are synthetic, not real people."];
        Credits.Visibility = fast ? Visibility.Collapsed : Visibility.Visible;
        Options.Visibility = settings.Enabled ? Visibility.Visible : Visibility.Collapsed;
        GooglePanel.Visibility = google ? Visibility.Visible : Visibility.Collapsed;
        LocalPanel.Visibility = local ? Visibility.Visible : Visibility.Collapsed;
        (settings.LocalSteps < 32 ? LocalFast : LocalQuality).IsChecked = true;
        GoogleRemove.Visibility = controller.HasGoogleTtsKey ? Visibility.Visible : Visibility.Collapsed;
        if (google && string.IsNullOrEmpty(GoogleStatus.Text))
            GoogleStatus.Text = controller.HasGoogleTtsKey ? Tr("A key is saved.", "Kayıtlı bir anahtar var.") : Tr("No key yet.", "Henüz anahtar yok.");
        DownloadPanel.Visibility = google || local || controller.DubbingInstalled ? Visibility.Collapsed : Visibility.Visible;
        ReadyPanel.Visibility = controller.DubbingInstalled ? Visibility.Visible : Visibility.Collapsed;
        DownloadButton.IsEnabled = !controller.DubbingDownloading;
        Progress.Visibility = ProgressText.Visibility = controller.DubbingDownloading ? Visibility.Visible : Visibility.Collapsed;
        Progress.Value = controller.DubbingProgress;
        ProgressText.Text = Localizer.Current["Downloading voices… %lld%%"]
            .Replace("%lld", ((int)(controller.DubbingProgress * 100)).ToString()).Replace("%%", "%");
        (settings.Output == DubbingOutput.Tv ? OnTv : OnComputer).IsChecked = true;
        OnlyNamed.IsChecked = settings.OnlyNamedSpeakers;
        Error.Text = controller.DubbingError ?? "";
        Error.Visibility = controller.DubbingError is null ? Visibility.Collapsed : Visibility.Visible;
        if (controller.ActiveNamedCast is { } named) BuildNamedVoices(named);
        else BuildVoices(settings.Cast);
        loading = false;
    }

    /// <summary>Adlı seslerle (Google, yerel) ses listesi: anlatıcı, ikinci konuşmacı, karakterler ve "karakter ekle".</summary>
    private void BuildNamedVoices(INamedVoiceCast cast)
    {
        Voices.Children.Clear();
        Voices.Children.Add(NamedRow(cast, Localizer.Current["Narrator and unnamed lines"], cast.Narrator, voice => controller?.SetNamedRoles(narrator: voice)));
        Voices.Children.Add(NamedRow(cast, Localizer.Current["Second speaker in dialogue"], cast.Partner, voice => controller?.SetNamedRoles(partner: voice)));
        Voices.Children.Add(new TextBlock { Text = Localizer.Current["Characters"], FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 4) });
        // Ana karakterler başta, ötekiler alfabetik.
        var names = cast.AssignedVoices.Keys
            .OrderBy(name => cast.MainCharacterKeys.Contains(name) ? 0 : 1)
            .ThenBy(name => name, StringComparer.Ordinal);
        foreach (var name in names)
            Voices.Children.Add(NamedRow(cast, DisplayName(name), cast.AssignedVoices[name], voice => controller?.AssignNamedVoice(voice, name)));

        var add = new Grid { Margin = new Thickness(0, 4, 0, 8) };
        add.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        add.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var box = new System.Windows.Controls.TextBox
        {
            Margin = new Thickness(0, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center,
            ToolTip = Tr("Character name as it appears in the subtitles, e.g. Cal", "Altyazıdaki adıyla karakter, ör. Cal"),
        };
        var button = new Button { Content = Tr("Add character", "Karakter ekle"), Style = (Style)FindResource("SecondaryButton") };
        void Add()
        {
            if (box.Text.Trim().Length == 0) return;
            controller?.AddNamedCharacter(box.Text);
            box.Text = "";
        }
        button.Click += (_, _) => Add();
        box.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Add(); };
        Grid.SetColumn(button, 1);
        add.Children.Add(box);
        add.Children.Add(button);
        Voices.Children.Add(add);
        Voices.Children.Add(new TextBlock
        {
            Text = Tr("New characters get an unused voice automatically (gender is guessed from the name) and keep it.",
                      "Yeni karakterlere kendiliğinden kullanılmamış bir ses verilir (cinsiyet addan tahmin edilir) ve hep o ses kalır."),
            Style = (Style)FindResource("HintText"), TextWrapping = TextWrapping.Wrap,
        });
    }

    private Grid NamedRow(INamedVoiceCast cast, string title, string selected, Action<string> choose)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var label = new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 12, 0) };
        var picker = new ComboBox { Margin = new Thickness(0, 0, 8, 0) };
        foreach (var voice in cast.Voices)
            picker.Items.Add(new ComboBoxItem
            {
                Content = voice.Label, Tag = voice.Name,
                IsSelected = string.Equals(voice.Name, selected, StringComparison.OrdinalIgnoreCase),
            });
        picker.SelectionChanged += (_, _) =>
        {
            if (!loading && picker.SelectedItem is ComboBoxItem { Tag: string voice }) choose(voice);
        };
        var listen = new Button { Content = Localizer.Current["Listen"] };
        listen.Click += async (_, _) =>
        {
            if (controller is not null && picker.SelectedItem is ComboBoxItem { Tag: string voice }) await controller.PreviewNamedVoiceAsync(voice);
        };
        Grid.SetColumn(picker, 1);
        Grid.SetColumn(listen, 2);
        row.Children.Add(label);
        row.Children.Add(picker);
        row.Children.Add(listen);
        return row;
    }

    private void BuildVoices(VoiceCast cast)
    {
        Voices.Children.Clear();
        Voices.Children.Add(VoiceRow(Localizer.Current["Narrator and unnamed lines"], cast.Narrator,
            voice => Update(s => s with { Dubbing = s.Dubbing with { Cast = WithRoles(s.Dubbing.Cast, narrator: voice) } })));
        Voices.Children.Add(VoiceRow(Localizer.Current["Second speaker in dialogue"], cast.Partner,
            voice => Update(s => s with { Dubbing = s.Dubbing with { Cast = WithRoles(s.Dubbing.Cast, partner: voice) } })));
        if (cast.Assignments.Count == 0) return;
        Voices.Children.Add(new TextBlock { Text = Localizer.Current["Characters"], FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 4) });
        foreach (var name in cast.Assignments.Keys.Order(StringComparer.Ordinal))
            Voices.Children.Add(VoiceRow(DisplayName(name), cast.Assignments[name], voice => controller?.AssignVoice(voice, name)));
    }

    private static VoiceCast WithRoles(VoiceCast cast, DubbingVoice? narrator = null, DubbingVoice? partner = null)
    {
        var copy = cast.Copy();
        if (narrator is { } n) copy.Narrator = n;
        if (partner is { } p) copy.Partner = p;
        return copy;
    }

    /// <summary>"OLD MAN" → "Old Man"</summary>
    private static string DisplayName(string name) =>
        string.Join(' ', name.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => char.ToUpperInvariant(word[0]) + word[1..]));

    private void OnEngine(object sender, RoutedEventArgs e)
    {
        if (loading || sender is not RadioButton { Tag: string tag }) return;
        var engine = Enum.Parse<DubbingEngine>(tag);
        Update(s => s with { Dubbing = s.Dubbing with { Engine = engine } });
    }

    private Grid VoiceRow(string title, DubbingVoice selected, Action<DubbingVoice> choose)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var label = new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 12, 0) };
        var picker = new ComboBox { Margin = new Thickness(0, 0, 8, 0) };
        foreach (var voice in DubbingVoices.All)
            picker.Items.Add(new ComboBoxItem { Content = Label(voice), Tag = voice, IsSelected = voice == selected });
        picker.SelectionChanged += (_, _) =>
        {
            if (!loading && picker.SelectedItem is ComboBoxItem { Tag: DubbingVoice voice }) choose(voice);
        };
        var listen = new Button { Content = Localizer.Current["Listen"] };
        listen.Click += async (_, _) =>
        {
            if (controller is not null && picker.SelectedItem is ComboBoxItem { Tag: DubbingVoice voice }) await controller.PreviewVoiceAsync(voice);
        };
        Grid.SetColumn(picker, 1);
        Grid.SetColumn(listen, 2);
        row.Children.Add(label);
        row.Children.Add(picker);
        row.Children.Add(listen);
        return row;
    }

    private void Update(Func<UserSettings, UserSettings> change)
    {
        if (!loading && controller is not null) controller.Settings = change(controller.Settings);
    }

    private void OnEnabled(object sender, RoutedEventArgs e) =>
        Update(s => s with { Dubbing = s.Dubbing with { Enabled = Enabled.IsChecked == true } });

    private void OnOutput(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string tag }) Update(s => s with { Dubbing = s.Dubbing with { Output = Enum.Parse<DubbingOutput>(tag) } });
    }

    private async void OnDownload(object sender, RoutedEventArgs e)
    {
        if (controller is not null) await controller.DownloadDubbingAsync();
    }

    private async void OnGoogleSave(object sender, RoutedEventArgs e)
    {
        if (controller is null || GoogleKey.Password.Trim().Length == 0) return;
        GoogleSave.IsEnabled = false;
        GoogleStatus.Text = Tr("Testing…", "Deneniyor…");
        try
        {
            var result = await controller.SaveGoogleTtsKeyAsync(GoogleKey.Password);
            GoogleKey.Clear();
            GoogleStatus.Text = result.State == GoogleTtsState.Valid
                ? Tr($"The key works ({result.ChirpVoices} Turkish Chirp 3 HD voices).", result.Message)
                : Tr("Key saved, but the test failed: ", "Anahtar kaydedildi ama deneme başarısız: ") + result.Message;
        }
        finally
        {
            GoogleSave.IsEnabled = true;
            Refresh();
        }
    }

    private void OnOnlyNamed(object sender, RoutedEventArgs e)
    {
        if (!loading && controller is not null) controller.SetOnlyNamedSpeakers(OnlyNamed.IsChecked == true);
    }

    private void OnLocalSteps(object sender, RoutedEventArgs e)
    {
        if (!loading && controller is not null && sender is RadioButton { Tag: string tag }) controller.SetLocalSteps(int.Parse(tag));
    }

    private void OnGoogleRemove(object sender, RoutedEventArgs e)
    {
        controller?.RemoveGoogleTtsKey();
        GoogleStatus.Text = Tr("Key removed.", "Anahtar kaldırıldı.");
        Refresh();
    }
}
