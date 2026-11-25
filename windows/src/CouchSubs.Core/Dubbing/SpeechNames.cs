// SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;

namespace CouchSubs.Core.Dubbing;

/// <summary>
/// Oyundaki İngilizce adların Türkçe okunuşu: ses motoru "Lucia"yı "Luçia", "Jason"ı "Jason" diye harf harf okumasın,
/// Türkçe dublajdaki gibi "Lusiya", "Ceysın" desin. Yalnız seslendirilen metne uygulanır; altyazı değişmez. Ekler korunur
/// ("Lucia'nın" → "Lusiya'nın").
/// </summary>
public static partial class SpeechNames
{
    private static readonly (string Name, string Spoken)[] Names =
    [
        ("Lucia", "Lusiya"),
        ("Jason", "Ceysın"),
        ("Cal", "Kal"),
        ("Donnie", "Doni"),
        ("Brian", "Brayın"),
        ("Boobie", "Bubi"),
        ("Dre'Quan", "Drekuan"),
        ("Raul", "Raul"),
        ("J-Dog", "Cey Dog"),
        ("Vice City", "Vays Siti"),
        ("Leonida", "Leonida"),
        ("Roxy", "Roksi"),
    ];

    /// <summary>Kısaltmalar Türkçe okunur. Uzun olan önce gelir ("Mrs." "Mr."den önce).</summary>
    private static readonly (string Written, string Spoken)[] Abbreviations =
    [
        ("LSPD", "el es pe de"),
        ("VCPD", "ve ce pe de"),
        ("NOOSE", "nus"),
        ("FIB", "ef ay bi"),
        ("FBI", "ef bi ay"),
        ("SWAT", "svat"),
        ("IAA", "ay ey ey"),
        ("DEA", "di i ey"),
        ("CIA", "si ay ey"),
        ("ATF", "ey ti ef"),
        ("EMT", "i em ti"),
        ("Mrs.", "Bayan"),
        ("Mr.", "Bay"),
        ("Ms.", "Bayan"),
        ("Dr.", "Doktor"),
    ];

    private static readonly Regex Pattern = new(
        @"(?<![\p{L}'’-])(" + string.Join("|", Names.SelectMany(n => new[] { Regex.Escape(n.Name), Regex.Escape(n.Name.ToUpperInvariant()) })) + @")(?![\p{L}-])",
        RegexOptions.CultureInvariant);

    private static readonly Dictionary<string, string> Lookup = Names
        .SelectMany(n => new[] { (n.Name, n.Spoken), (n.Name.ToUpperInvariant(), n.Spoken) })
        .DistinctBy(pair => pair.Item1)
        .ToDictionary(pair => pair.Item1, pair => pair.Item2, StringComparer.Ordinal);

    private static readonly Regex AbbreviationPattern = new(
        @"(?<![\p{L}'’-])(" + string.Join("|", Abbreviations.Select(item => Regex.Escape(item.Written))) + @")(?![\p{L}])",
        RegexOptions.CultureInvariant);

    private static readonly Dictionary<string, string> AbbreviationLookup = Abbreviations
        .ToDictionary(item => item.Written, item => item.Spoken, StringComparer.Ordinal);

    public static string Respell(string text) =>
        AbbreviationPattern.Replace(Pattern.Replace(text, match => Lookup[match.Value]), match => AbbreviationLookup[match.Value]);

    /// <summary>
    /// Altyazıdaki ses açıklamaları ("[ikisi de güler]", "[müzik]", "*iç çeker*") seslendirilmez; geriye konuşma kalmazsa boş döner.
    /// </summary>
    public static string WithoutSoundTags(string text) => Collapse(SoundTag().Replace(text, " "));

    /// <summary>
    /// OmniVoice bilinen sahne notlarını kendi ses etiketine çevirir ("[güler]" → "[laughter]"). Bilinmeyen notlar (müzik) atılır.
    /// Pocket ve diğer motorlar <see cref="WithoutSoundTags"/> kullanır.
    /// </summary>
    public static string ForOmniVoice(string text) => Collapse(SoundTag().Replace(text, match => OmniTag(match.Value)));

    private static string OmniTag(string raw)
    {
        var text = raw.ToLowerInvariant();
        if (text.Contains("gül") || text.Contains("laugh") || text.Contains("hahaha") || text.Contains("hehe")) return " [laughter] ";
        if (text.Contains("iç çek") || text.Contains("sigh")) return " [sigh] ";
        if (text.Contains("öksür") || text.Contains("cough")) return " [cough] ";
        if (text.Contains("nefes") || text.Contains("breath") || text.Contains("gasp")) return " [breath] ";
        if (text.Contains("bağır") || text.Contains("scream") || text.Contains("yell")) return " [scream] ";
        if (text.Contains("fısıld") || text.Contains("whisper")) return " [whisper] ";
        if (text.Contains("alkış") || text.Contains("applause") || text.Contains("clap")) return " [applause] ";
        if (text.Contains("ağla") || text.Contains("cry") || text.Contains("sob")) return " [cry] ";
        return " ";
    }

    private static string Collapse(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\b(güler|gülüyor|iç çeker|öksürür|bağırır|müzik|alkış|laughs?|sighs?|music)\b[^)]*\)|\*[^*]+\*|♪[^♪]*♪?", RegexOptions.IgnoreCase)]
    private static partial Regex SoundTag();
}
