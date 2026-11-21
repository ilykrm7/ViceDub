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

    private static readonly Regex Pattern = new(
        @"(?<![\p{L}'’-])(" + string.Join("|", Names.SelectMany(n => new[] { Regex.Escape(n.Name), Regex.Escape(n.Name.ToUpperInvariant()) })) + @")(?![\p{L}-])",
        RegexOptions.CultureInvariant);

    private static readonly Dictionary<string, string> Lookup = Names
        .SelectMany(n => new[] { (n.Name, n.Spoken), (n.Name.ToUpperInvariant(), n.Spoken) })
        .DistinctBy(pair => pair.Item1)
        .ToDictionary(pair => pair.Item1, pair => pair.Item2, StringComparer.Ordinal);

    public static string Respell(string text) => Pattern.Replace(text, match => Lookup[match.Value]);

    /// <summary>
    /// Altyazıdaki ses açıklamaları ("[ikisi de güler]", "[müzik]", "*iç çeker*") seslendirilmez; geriye konuşma kalmazsa boş döner.
    /// </summary>
    public static string WithoutSoundTags(string text) =>
        string.Join(' ', SoundTag().Replace(text, " ").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\b(güler|gülüyor|iç çeker|öksürür|bağırır|müzik|alkış|laughs?|sighs?|music)\b[^)]*\)|\*[^*]+\*|♪[^♪]*♪?", RegexOptions.IgnoreCase)]
    private static partial Regex SoundTag();
}
