// SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json.Serialization;

namespace CouchSubs.Core.Dubbing;

/// <summary>Adıyla seçilen bir ses (Google Chirp ya da yerel OmniVoice).</summary>
/// <param name="Name">Kayıttaki ad ("Orus", "erkek-derin").</param>
/// <param name="Style">Ayar listesinde görünen kısa tarif, Türkçe.</param>
/// <param name="Instruct">Yerel motorda sesin tasarımı ("male, middle-aged, low pitch"); Google'da null.</param>
/// <param name="Seed">Yerel motorda tasarımın sabit tohumu: aynı tohum hep aynı sesi verir.</param>
/// <param name="Title">Listede adın yerine görünen başlık ("Erkek 1"); null ise ad.</param>
/// <param name="Reference">
/// Yerel motorda sesin tasarlandığı örnek cümle: sesin karakteri (sert, şakacı) bu cümlenin söylenişinden gelir; null ise
/// sunucunun genel örnek cümlesi.
/// </param>
public sealed record NamedVoice(string Name, VoiceGender Gender, string Style, string? Instruct = null, int Seed = 0, string? Title = null,
    string? Reference = null)
{
    /// <summary>Bir ana karaktere özel ses (ör. Cal): adı bilinmeyen yeni karakterlere dağıtılmaz.</summary>
    public bool Reserved { get; init; }

    /// <summary>Ayar listesindeki ad: "Orus (erkek, sert)".</summary>
    public string Label => $"{Title ?? Name} ({(Gender == VoiceGender.Female ? "kadın" : "erkek")}, {Style})";
}

/// <summary>Adlı seslerle karakter dağıtımı; dublaj motoru türünü bilmeden kullanır.</summary>
public interface INamedVoiceCast
{
    IReadOnlyList<NamedVoice> Voices { get; }
    /// <summary>İlk satırlarından önce sesi seçili ana karakterler (adın büyük harfli biçimi).</summary>
    IReadOnlyCollection<string> MainCharacterKeys { get; }
    IReadOnlyDictionary<string, string> AssignedVoices { get; }
    string Narrator { get; set; }
    string Partner { get; set; }
    /// <summary>Satırın sesi; yeni bir ad ilk kez görülünce ona kullanılmamış bir ses ayrılır (değişti: true).</summary>
    string VoiceFor(SpokenLine line, out bool assigned);
    void Assign(string voice, string name);
    NamedVoice? Find(string name);
    /// <summary>Motor yanıt vermezse aynı karakterin Pocket TTS'teki yedek sesi (aynı cinsiyet, hep aynı ses).</summary>
    DubbingVoice FallbackFor(string voice);
    INamedVoiceCast CopyCast();
}

/// <summary>
/// <see cref="VoiceCast"/> ile aynı kurallar, adlı bir ses listesiyle: her konuşmacı adı kalıcı olarak bir sese bağlanır
/// (ayarlardan değiştirilebilir); yeni karaktere addan cinsiyet tahminiyle en az kullanılan ses verilir. Etiketsiz satırlar
/// anlatıcı sesiyle, tireyle değişen konuşmalar iki ses arasında sırayla okunur.
/// </summary>
public abstract class NamedVoiceCast<TSelf> : INamedVoiceCast where TSelf : NamedVoiceCast<TSelf>, new()
{
    /// <summary>Adın büyük harfli biçimi → ses adı.</summary>
    public Dictionary<string, string> Assignments { get; init; } = new(StringComparer.Ordinal);
    public string Narrator { get; set; } = "";
    /// <summary>Tireli konuşmada sıradaki kişinin sesi.</summary>
    public string Partner { get; set; } = "";

    private bool _lastWasPartner;

    [JsonIgnore] public abstract IReadOnlyList<NamedVoice> Voices { get; }
    [JsonIgnore] public abstract IReadOnlyCollection<string> MainCharacterKeys { get; }
    [JsonIgnore] public IReadOnlyDictionary<string, string> AssignedVoices => Assignments;

    public static string Key(string name) => VoiceCast.Key(name);

    public string VoiceFor(SpokenLine line, out bool assigned)
    {
        assigned = false;
        if (line.Speaker is { } speaker)
        {
            _lastWasPartner = false;
            var key = Key(speaker);
            if (Assignments.TryGetValue(key, out var known) && Find(known) is not null) return known;
            var voice = Pick(NameGender.Likely(speaker));
            Assignments[key] = voice;
            assigned = true;
            return voice;
        }
        if (line.NewTurn) _lastWasPartner = !_lastWasPartner;
        return _lastWasPartner ? Partner : Narrator;
    }

    public void Assign(string voice, string name) => Assignments[Key(name)] = voice;

    /// <summary>
    /// Eski kuralla (cinsiyet bilinmeyince herhangi bir ses) verilmiş, adına uymayan sesleri düzeltir: adı kesin
    /// tanınan ya da tahmini cinsiyeti sesin cinsiyetinden farklı olan yan karaktere uygun ses verilir. Ana karakterlere
    /// ve grup etiketlerine ("LOCALS", "IN SPANISH") dokunulmaz. Bir şey değiştiyse true.
    /// </summary>
    public bool FixGenders(IEnumerable<string>? keys = null)
    {
        var changed = false;
        foreach (var key in (keys ?? Assignments.Keys).ToList())
        {
            if (MainCharacterKeys.Contains(key) || key.Contains(' ') || key.EndsWith('S') || !Assignments.TryGetValue(key, out var current)) continue;
            if (Find(current) is not { } voice) continue;
            var wanted = NameGender.Likely(key);
            if (voice.Gender == wanted) continue;
            Assignments.Remove(key);
            Assignments[key] = Pick(wanted);
            changed = true;
        }
        return changed;
    }

    public NamedVoice? Find(string name) =>
        Voices.FirstOrDefault(voice => string.Equals(voice.Name, name, StringComparison.OrdinalIgnoreCase));

    public DubbingVoice FallbackFor(string voice)
    {
        var index = (int)((uint)voice.Aggregate(17, (hash, c) => unchecked(hash * 31 + char.ToLowerInvariant(c))) % 3);
        return Find(voice)?.Gender == VoiceGender.Female
            ? index switch { 0 => DubbingVoice.Female1, 1 => DubbingVoice.Female2, _ => DubbingVoice.Female3 }
            : index switch { 0 => DubbingVoice.Male1, 1 => DubbingVoice.Male2, _ => DubbingVoice.Male3 };
    }

    public TSelf Copy() => new()
    {
        Assignments = new Dictionary<string, string>(Assignments, StringComparer.Ordinal),
        Narrator = Narrator,
        Partner = Partner,
    };

    public INamedVoiceCast CopyCast() => Copy();

    /// <summary>Yeni karakter için en az kullanılan ses; anlatıcı ve ikinci konuşmacı sesleri en sona kalır.</summary>
    private string Pick(VoiceGender? gender)
    {
        var uses = Voices.ToDictionary(voice => voice.Name, _ => 0, StringComparer.OrdinalIgnoreCase);
        foreach (var voice in Assignments.Values)
            if (uses.ContainsKey(voice)) uses[voice]++;
        if (uses.ContainsKey(Narrator)) uses[Narrator]++;
        if (uses.ContainsKey(Partner)) uses[Partner]++;
        return Voices
            .Select((voice, index) => (voice, index))
            .Where(item => !item.voice.Reserved && (gender is null || item.voice.Gender == gender))
            .OrderBy(item => uses[item.voice.Name]).ThenBy(item => item.index)
            .First().voice.Name;
    }
}
