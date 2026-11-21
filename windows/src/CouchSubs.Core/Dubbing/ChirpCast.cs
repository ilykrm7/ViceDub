// SPDX-License-Identifier: AGPL-3.0-only

namespace CouchSubs.Core.Dubbing;

/// <summary>Google Cloud Text-to-Speech'in Chirp 3 HD sesleri: her dilde aynı 30 ses; Türkçe adları "tr-TR-Chirp3-HD-&lt;Ad&gt;".</summary>
public static class ChirpVoices
{
    public const string LanguageCode = "tr-TR";
    public const string Prefix = "tr-TR-Chirp3-HD-";

    public static readonly IReadOnlyList<NamedVoice> All =
    [
        new("Achernar", VoiceGender.Female, "yumuşak"),
        new("Aoede", VoiceGender.Female, "ferah"),
        new("Autonoe", VoiceGender.Female, "parlak"),
        new("Callirrhoe", VoiceGender.Female, "rahat"),
        new("Despina", VoiceGender.Female, "akıcı"),
        new("Erinome", VoiceGender.Female, "net"),
        new("Gacrux", VoiceGender.Female, "olgun"),
        new("Kore", VoiceGender.Female, "kararlı"),
        new("Laomedeia", VoiceGender.Female, "neşeli"),
        new("Leda", VoiceGender.Female, "genç"),
        new("Pulcherrima", VoiceGender.Female, "atılgan"),
        new("Sulafat", VoiceGender.Female, "sıcak"),
        new("Vindemiatrix", VoiceGender.Female, "nazik"),
        new("Zephyr", VoiceGender.Female, "aydınlık"),
        new("Achird", VoiceGender.Male, "samimi"),
        new("Algenib", VoiceGender.Male, "boğuk"),
        new("Algieba", VoiceGender.Male, "akıcı"),
        new("Alnilam", VoiceGender.Male, "kararlı"),
        new("Charon", VoiceGender.Male, "anlatıcı"),
        new("Enceladus", VoiceGender.Male, "nefesli"),
        new("Fenrir", VoiceGender.Male, "heyecanlı"),
        new("Iapetus", VoiceGender.Male, "net"),
        new("Orus", VoiceGender.Male, "sert"),
        new("Puck", VoiceGender.Male, "neşeli"),
        new("Rasalgethi", VoiceGender.Male, "bilgili"),
        new("Sadachbia", VoiceGender.Male, "canlı"),
        new("Sadaltager", VoiceGender.Male, "bilge"),
        new("Schedar", VoiceGender.Male, "dengeli"),
        new("Umbriel", VoiceGender.Male, "rahat"),
        new("Zubenelgenubi", VoiceGender.Male, "gündelik"),
    ];

    public static NamedVoice? Find(string name) =>
        All.FirstOrDefault(voice => string.Equals(voice.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>"Orus" → "tr-TR-Chirp3-HD-Orus"</summary>
    public static string FullName(string name) => name.StartsWith(Prefix, StringComparison.Ordinal) ? name : Prefix + name;

    /// <summary>Google yanıt vermezse aynı karakterin Pocket TTS'teki yedek sesi (aynı cinsiyet, adına göre hep aynı ses).</summary>
    public static DubbingVoice Fallback(string name) => new ChirpCast().FallbackFor(name);
}

/// <summary>Google Chirp sesleriyle karakter dağıtımı; ana karakterlerin sesleri baştan seçilidir.</summary>
public sealed class ChirpCast : NamedVoiceCast<ChirpCast>
{
    /// <summary>GTA 6'nın ana karakterleri: ilk satırlarından önce sesleri hazır.</summary>
    public static IReadOnlyDictionary<string, string> MainCharacters { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["JASON"] = "Orus",
        ["LUCIA"] = "Kore",
    };

    public ChirpCast()
    {
        Assignments = new Dictionary<string, string>(MainCharacters, StringComparer.Ordinal);
        Narrator = "Iapetus";
        Partner = "Aoede";
    }

    public override IReadOnlyList<NamedVoice> Voices => ChirpVoices.All;
    public override IReadOnlyCollection<string> MainCharacterKeys => (IReadOnlyCollection<string>)MainCharacters.Keys;
}
