// SPDX-License-Identifier: AGPL-3.0-only

namespace CouchSubs.Core.Dubbing;

/// <summary>
/// Yerel OmniVoice (k2-fsa, VoiceStudio) sesleri. Model hazır ses getirmez: her ses bir kez tarifiyle (cinsiyet, yaş, ses
/// perdesi) ve sabit bir tohumla tasarlanır, sonra hep o kayıttan klonlanır. Tarif ve tohum değişmedikçe ses aynı kalır.
/// </summary>
public static class OmniVoices
{
    public static readonly IReadOnlyList<NamedVoice> All =
    [
        new("erkek-derin", VoiceGender.Male, "orta yaş, kalın", "male, middle-aged, low pitch", 11, "Erkek 1"),
        new("erkek-genc", VoiceGender.Male, "genç, canlı", "male, young adult, high pitch", 44, "Erkek 2"),
        new("erkek-olgun", VoiceGender.Male, "orta yaş", "male, middle-aged, moderate pitch", 55, "Erkek 3"),
        new("erkek-sert", VoiceGender.Male, "orta yaş, çok kalın", "male, middle-aged, very low pitch", 71, "Erkek 4"),
        new("erkek-delikanli", VoiceGender.Male, "genç", "male, young adult, moderate pitch", 21, "Erkek 5"),
        new("erkek-genc-kalin", VoiceGender.Male, "genç, kalın", "male, young adult, low pitch", 91, "Erkek 6"),
        new("erkek-tiz", VoiceGender.Male, "orta yaş, ince", "male, middle-aged, high pitch", 101, "Erkek 7"),
        new("erkek-yasli", VoiceGender.Male, "yaşlı, kalın", "male, elderly, low pitch", 61, "Erkek 8"),
        new("erkek-yasli-2", VoiceGender.Male, "yaşlı", "male, elderly, moderate pitch", 62, "Erkek 9"),
        new("erkek-ergen", VoiceGender.Male, "ergen", "male, teenager, moderate pitch", 81, "Erkek 10"),
        new("kadin-genc", VoiceGender.Female, "genç", "female, young adult, moderate pitch", 22, "Kadın 1"),
        new("kadin-tatli", VoiceGender.Female, "genç, ince", "female, young adult, high pitch", 32, "Kadın 2"),
        new("kadin-olgun", VoiceGender.Female, "orta yaş", "female, middle-aged, moderate pitch", 42, "Kadın 3"),
        new("kadin-kalin", VoiceGender.Female, "orta yaş, kalın", "female, middle-aged, low pitch", 52, "Kadın 4"),
        new("kadin-genc-kalin", VoiceGender.Female, "genç, kalın", "female, young adult, low pitch", 93, "Kadın 5"),
        new("kadin-yasli", VoiceGender.Female, "yaşlı", "female, elderly, moderate pitch", 63, "Kadın 6"),
        new("kadin-ergen", VoiceGender.Female, "ergen", "female, teenager, high pitch", 83, "Kadın 7"),
        // Ana karakterlere özel sesler: Kerim'in adaylardan seçtikleri. Sesin karakteri örnek cümlenin söylenişinden gelir.
        new("cal", VoiceGender.Male, "genç, şakacı", "male, young adult, high pitch", 4104, "Cal",
            "[laughter] Dostum, ciddi misin? Bu iş tam bana göre, hiç merak etme!") { Reserved = true },
        new("jason", VoiceGender.Male, "yakışıklı, esprili, güçlü", "male, middle-aged, low pitch", 3205, "Jason",
            "[laughter] Tamam, tamam, haklısın. Ama itiraf et, bu plan biraz da olsa harikaydı.") { Reserved = true },
        new("lucia", VoiceGender.Female, "genç, seksi", "female, young adult, moderate pitch", 5206, "Lucia",
            "Hmm, demek beni özledin. Gel bakalım, biraz daha yaklaş da konuşalım.") { Reserved = true },
    ];

    public static NamedVoice? Find(string name) =>
        All.FirstOrDefault(voice => string.Equals(voice.Name, name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Yerel OmniVoice sesleriyle karakter dağıtımı; ana karakterlerin sesleri baştan seçilidir.</summary>
public sealed class OmniCast : NamedVoiceCast<OmniCast>
{
    public static IReadOnlyDictionary<string, string> MainCharacters { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["JASON"] = "jason",
        ["LUCIA"] = "lucia",
        ["CAL"] = "cal",
    };

    public OmniCast()
    {
        Assignments = new Dictionary<string, string>(MainCharacters, StringComparer.Ordinal);
        Narrator = "erkek-olgun";
        Partner = "kadin-olgun";
    }

    public override IReadOnlyList<NamedVoice> Voices => OmniVoices.All;
    public override IReadOnlyCollection<string> MainCharacterKeys => (IReadOnlyCollection<string>)MainCharacters.Keys;
}
