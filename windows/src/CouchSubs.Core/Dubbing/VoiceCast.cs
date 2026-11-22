// SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json.Serialization;

namespace CouchSubs.Core.Dubbing;

/// <summary>Dublaj sesleri: Pocket TTS Turkish'in hazır sesleri (yapay, gerçek kişi değil).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DubbingVoice>))]
public enum DubbingVoice { Female1, Female2, Female3, Male1, Male2, Male3 }

public enum VoiceGender { Female, Male }

public static class DubbingVoices
{
    public static readonly DubbingVoice[] All = Enum.GetValues<DubbingVoice>();

    /// <summary>Modeldeki dosya adı ("female_1").</summary>
    public static string FileName(this DubbingVoice voice) => voice switch
    {
        DubbingVoice.Female1 => "female_1",
        DubbingVoice.Female2 => "female_2",
        DubbingVoice.Female3 => "female_3",
        DubbingVoice.Male1 => "male_1",
        DubbingVoice.Male2 => "male_2",
        _ => "male_3",
    };

    public static VoiceGender Gender(this DubbingVoice voice) =>
        voice is DubbingVoice.Female1 or DubbingVoice.Female2 or DubbingVoice.Female3 ? VoiceGender.Female : VoiceGender.Male;
}

/// <summary>
/// Karakterlere ses dağıtır (Mac: VoiceCast.swift). Her konuşmacı adı kalıcı olarak bir sese bağlanır; etiketsiz
/// satırlar anlatıcı sesiyle, tireyle değişen konuşmalar iki ses arasında sırayla okunur.
/// </summary>
public sealed class VoiceCast
{
    /// <summary>Adın büyük harfli biçimi → ses. Ayarlardan değiştirilebilir.</summary>
    public Dictionary<string, DubbingVoice> Assignments { get; init; } = new(StringComparer.Ordinal);
    public DubbingVoice Narrator { get; set; } = DubbingVoice.Male1;
    /// <summary>Tireli konuşmada sıradaki kişinin sesi.</summary>
    public DubbingVoice Partner { get; set; } = DubbingVoice.Female1;

    private bool _lastWasPartner;

    public static string Key(string name) => name.ToUpperInvariant();

    /// <summary>Satırın sesi; yeni bir ad ilk kez görülünce ona bir ses ayrılır (değişti: true).</summary>
    public DubbingVoice VoiceFor(SpokenLine line, out bool assigned)
    {
        assigned = false;
        if (line.Speaker is { } speaker)
        {
            _lastWasPartner = false;
            var key = Key(speaker);
            if (Assignments.TryGetValue(key, out var known)) return known;
            var voice = Pick(NameGender.Guess(speaker));
            Assignments[key] = voice;
            assigned = true;
            return voice;
        }
        if (line.NewTurn) _lastWasPartner = !_lastWasPartner;
        return _lastWasPartner ? Partner : Narrator;
    }

    public void Assign(DubbingVoice voice, string name) => Assignments[Key(name)] = voice;

    public VoiceCast Copy() => new()
    {
        Assignments = new Dictionary<string, DubbingVoice>(Assignments, StringComparer.Ordinal),
        Narrator = Narrator,
        Partner = Partner,
    };

    /// <summary>Yeni karakter için en az kullanılan ses; anlatıcı sesi en sona kalır.</summary>
    private DubbingVoice Pick(VoiceGender? gender)
    {
        var uses = DubbingVoices.All.ToDictionary(voice => voice, _ => 0);
        foreach (var voice in Assignments.Values) uses[voice]++;
        uses[Narrator]++;
        return DubbingVoices.All
            .Where(voice => gender is null || voice.Gender() == gender)
            .OrderBy(voice => uses[voice]).ThenBy(voice => (int)voice)
            .First();
    }
}

/// <summary>Addan cinsiyet tahmini: oyun karakterleri ve yaygın İngilizce adlar (Mac ile aynı listeler).</summary>
public static class NameGender
{
    private static readonly HashSet<string> Female = new(StringComparer.Ordinal)
    {
        "freya", "faye", "angrboda", "sif", "thrud", "ellie", "abby", "dina", "tess", "marlene", "riley", "aloy", "elisabet",
        "beta", "mary", "jane", "mj", "may", "rio", "hailey", "lara", "jill", "claire", "ada", "ashley", "tifa", "aerith",
        "yuffie", "jessie", "yuna", "lulu", "rikku", "ciri", "yennefer", "triss", "kassandra", "aya", "evie", "lydia",
        "anna", "emma", "olivia", "sophia", "isabella", "mia", "amelia", "harper", "evelyn", "abigail", "emily", "ella",
        "elizabeth", "sofia", "avery", "scarlett", "grace", "chloe", "victoria", "lily", "hannah", "zoe", "nora", "sarah",
        "rachel", "rebecca", "laura", "julia", "maria", "kate", "katie", "lucy", "alice", "eve", "helen", "linda", "susan",
        "karen", "nancy", "lisa", "betty", "margaret", "sandra", "kim", "mother", "mom", "mum", "queen", "princess", "lady",
        "girl", "woman", "sister", "aunt", "grandma", "witch", "goddess", "daughter", "wife",
        // GTA 6
        "lucia", "roxy", "waitress", "mrs", "miss", "ms",
        // ViceDub: yaygın kadın adları (İngilizce, İspanyolca, İtalyanca) ve unvanlar
        "kat", "kathy", "katherine", "catherine", "peggy", "shirley", "barbara", "patricia", "jennifer", "jessica", "amanda",
        "stephanie", "nicole", "michelle", "kimberly", "deborah", "samantha", "megan", "brittany", "tiffany", "crystal",
        "destiny", "jasmine", "mercedes", "carmen", "rosa", "ana", "isabel", "gabriela", "valeria", "camila", "daniela",
        "paola", "lupe", "guadalupe", "marisol", "yolanda", "esperanza", "amber", "heather", "tanya", "tasha", "keisha",
        "brianna", "aaliyah", "ebony", "monique", "latoya", "priscilla", "veronica", "tracy", "wendy", "molly", "holly",
        "jenny", "becky", "debbie", "donna", "carol", "diane", "janet", "joan", "judy", "cheryl", "denise", "tammy",
        "brandy", "candy", "cindy", "mandy", "sandy", "stacy", "kelly", "erin", "dana", "gina", "tina", "nina", "rita",
        "lola", "bianca", "giulia", "francesca", "chiara", "sara", "elena", "natalia", "nadia", "olga", "irina", "yuki",
        "madam", "madame", "ma'am", "girlfriend", "nurse", "stewardess", "actress", "hostess", "grandmother", "granny",
        // Kısaltılmış kadın adları: -i/-y ile bittiği için erkek sanılıyordu (Kerim: "Vicki kadın").
        "vicki", "vicky", "vickie", "nikki", "becca", "trish", "patty", "sally", "polly", "dolly", "bonnie", "connie",
        "lori", "sherry", "cherry", "kristy", "christy", "misty", "kristen", "kirsten", "brenda", "gloria", "dorothy",
        "doris", "agnes", "edna", "ethel", "mabel", "marge", "maggie", "meg", "beth", "liz", "abbie", "gabby", "debra",
        "tamara", "trixie", "roxanne", "suzy", "susie", "lexi", "kayla", "kylie", "brooke", "paige", "dancer",
        "stripper", "bride", "mistress", "duchess", "empress", "heiress", "landlady", "saleswoman", "policewoman",
    };

    private static readonly HashSet<string> Male = new(StringComparer.Ordinal)
    {
        "kratos", "atreus", "mimir", "baldur", "thor", "odin", "brok", "sindri", "tyr", "heimdall", "freyr", "durlin", "joel",
        "tommy", "bill", "henry", "jesse", "lev", "isaac", "owen", "manny", "jerry", "rost", "erend", "varl", "sylens",
        "kotallo", "peter", "miles", "harry", "otto", "kraven", "venom", "norman", "aaron", "ganke", "leon", "chris",
        "albert", "wesker", "ethan", "cloud", "barret", "zack", "sephiroth", "noctis", "tidus", "auron", "geralt",
        "jaskier", "alexios", "bayek", "ezio", "altair", "connor", "edward", "arthur", "dutch", "john", "micah", "hosea",
        "nathan", "nate", "drake", "sully", "jin", "khotun", "deacon", "boozer", "james", "robert", "michael", "william",
        "david", "richard", "joseph", "thomas", "charles", "daniel", "matthew", "anthony", "mark", "paul", "steven",
        "andrew", "kenneth", "kevin", "brian", "george", "jack", "jacob", "luke", "max", "father", "dad", "boy", "king",
        "prince", "lord", "sir", "man", "brother", "uncle", "grandpa", "son", "husband", "soldier", "guard", "captain",
        "commander", "general",
        // GTA 6
        "jason", "cal", "raul", "brian", "boobie", "dre'quan", "drequan", "donnie", "mr", "bouncer", "police", "cop", "officer",
        "trooper", "deputy", "sheriff", "thug", "gangster", "dealer",
        // ViceDub: yaygın erkek adları; -a ile bittiği hâlde erkek olanlar (mattia, luca, andrea...) da burada
        "mattia", "luca", "andrea", "nicola", "joshua", "ezra", "elijah", "noah", "jonah", "isaiah", "micah", "nikita",
        "carlos", "juan", "jose", "luis", "miguel", "pedro", "diego", "javier", "alejandro", "mateo", "marco", "antonio",
        "francisco", "ricardo", "eduardo", "fernando", "roberto", "manuel", "rafael", "sergio", "oscar", "victor", "hector",
        "andres", "pablo", "jorge", "tony", "frank", "mike", "joe", "dave", "steve", "rick", "ray", "eddie", "vince", "nick",
        "rico", "leo", "sal", "vinny", "tito", "chico", "papi", "bro", "dude", "guy", "mister", "boss", "chief", "detective",
        "agent", "sergeant", "lieutenant", "pilot", "aviator", "driver", "bartender", "doorman", "janitor", "priest",
    };

    /// <summary>
    /// Kesin tanınmayan ad için tahmin: kadın adı kalıbıyla (-a, -ia, -ina, -elle, -ette, -lyn) biten ad kadın; geri kalan
    /// (çoğunlukla soyadı: "Méndez", "Galecki") erkek. GTA'da yan karakterlerin çoğu erkek; eskiden en az kullanılan ses
    /// verildiği için polisler kadın sesiyle konuşuyordu.
    /// </summary>
    public static VoiceGender Likely(string name)
    {
        if (Guess(name) is { } known) return known;
        var last = name.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "";
        string[] femaleEndings = ["a", "elle", "ette", "lyn", "lynn", "een", "anne"];
        return last.Length > 2 && femaleEndings.Any(last.EndsWith) ? VoiceGender.Female : VoiceGender.Male;
    }

    public static VoiceGender? Guess(string name)
    {
        var lower = name.ToLowerInvariant();
        if (Female.Contains(lower)) return VoiceGender.Female;
        if (Male.Contains(lower)) return VoiceGender.Male;
        // Çok sözcüklü adda sözcüklere bakılır ("OLD MAN", "Mary Jane").
        foreach (var word in lower.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (Female.Contains(word)) return VoiceGender.Female;
            if (Male.Contains(word)) return VoiceGender.Male;
        }
        return null;
    }
}
