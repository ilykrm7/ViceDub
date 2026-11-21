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
    /// <summary>Karakterin cinsiyeti kesin biliniyor mu (Gemini'den ya da kullanıcıdan); bilinmiyorsa addan tahmin edilir.</summary>
    bool KnowsGender(string name);
    /// <summary>Cinsiyeti kaydeder; karakterin sesi o cinsiyetten değilse uygun ses verilir. Bir şey değiştiyse true.</summary>
    bool SetGender(string name, VoiceGender gender);
    NamedVoice? Find(string name);
    /// <summary>Karakterin sesini ve bilinen cinsiyetini unutur (bozuk okunmuş sahte ad); bir sonraki satırda yeniden ses seçilir.</summary>
    bool Forget(string name);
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
    /// <summary>
    /// Adın büyük harfli biçimi → kesin bilinen cinsiyet (Gemini'ye sorulan ya da kullanıcının söylediği). Addan tahminin
    /// önüne geçer: "Andy" listede erkek görünür ama oyunda kadın.
    /// </summary>
    public Dictionary<string, VoiceGender> Genders { get; init; } = new(StringComparer.Ordinal);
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
            // OCR adı bozuk okuduysa ("MNDEZ", "GALÈCKI") yeni karakter açılmaz; bilinen karakterin sesi kullanılır.
            if (SameCharacter(key) is { } alias && Find(Assignments[alias]) is not null)
            {
                Assignments[key] = Assignments[alias];
                assigned = true;
                return Assignments[key];
            }
            var voice = Pick(GenderOf(speaker));
            Assignments[key] = voice;
            assigned = true;
            return voice;
        }
        if (line.NewTurn) _lastWasPartner = !_lastWasPartner;
        return _lastWasPartner ? Partner : Narrator;
    }

    public void Assign(string voice, string name) => Assignments[Key(name)] = voice;

    /// <summary>Bilinen cinsiyet; yoksa addan tahmin.</summary>
    public VoiceGender GenderOf(string name) => Genders.TryGetValue(Key(name), out var known) ? known : NameGender.Likely(name);

    public bool KnowsGender(string name) => Genders.ContainsKey(Key(name));

    public bool Forget(string name)
    {
        var key = Key(name);
        var removed = Assignments.Remove(key);
        return Genders.Remove(key) || removed;
    }

    public bool SetGender(string name, VoiceGender gender)
    {
        var key = Key(name);
        var changed = !Genders.TryGetValue(key, out var old) || old != gender;
        Genders[key] = gender;
        if (Assignments.TryGetValue(key, out var current) && Find(current) is { } voice && voice.Gender != gender && !MainCharacterKeys.Contains(key))
        {
            Assignments.Remove(key);
            Assignments[key] = Pick(gender);
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// Yeni görünen adın, bilinen bir karakterin OCR'la bozulmuş hâli olup olmadığı: aksanlar atılınca aynıysa ya da
    /// (en az 4 harfli adlarda) tek harf farkı varsa o karakterin anahtarı. Ana karakterlerin ayrılmış sesleri yalnız
    /// aksan farkında geçer ("MASON" Jason'ın sesini almasın).
    /// </summary>
    internal string? SameCharacter(string key)
    {
        var plain = Plain(key);
        string? close = null;
        foreach (var (known, voice) in Assignments)
        {
            var other = Plain(known);
            if (other == plain) return known;
            // Rakamla ayrılan adlar ("Polis 1", "Polis 2") ayrı kişilerdir.
            if (close is null && plain.Length >= 4 && other.Length >= 4 && !plain.Any(char.IsDigit) && !other.Any(char.IsDigit)
                && !MainCharacterKeys.Contains(known) && Find(voice) is { Reserved: false }
                && Distance(plain, other) <= 1)
                close = known;
        }
        return close;
    }

    private static string Plain(string key) =>
        string.Concat(key.Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c)))
            .ToUpperInvariant();

    /// <summary>Levenshtein uzaklığı (en çok 2'ye kadar doğru; daha fazlası 2 sayılır).</summary>
    private static int Distance(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 1) return 2;
        var previous = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var current = new int[b.Length + 1];
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            previous = current;
        }
        return Math.Min(2, previous[b.Length]);
    }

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
            var wanted = GenderOf(key);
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
        Genders = new Dictionary<string, VoiceGender>(Genders, StringComparer.Ordinal),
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
