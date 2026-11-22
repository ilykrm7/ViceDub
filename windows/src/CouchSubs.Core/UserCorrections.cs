// SPDX-License-Identifier: AGPL-3.0-only

using System.Text;
using System.Text.Json;
using CouchSubs.Core.Dubbing;

namespace CouchSubs.Core;

/// <summary>
/// ViceDub: kullanıcının Geçmiş'te düzelttiği çeviriler (İngilizce cümle → Türkçe). Aynı cümle oyunda yeniden geçince
/// çeviri motoruna gitmeden bu Türkçe gösterilir ve seslendirilir. Anahtar konuşan adı olmadan cümledir; büyük/küçük harf,
/// noktalama ve boşluk farkı yok sayılır (yazı tanıma aynı satırı her seferinde biraz farklı okuyabiliyor).
/// </summary>
public sealed class UserCorrections
{
    public sealed record Entry(string Source, string Translation, DateTime Date);

    private readonly string? file;
    private readonly object gate = new();
    private readonly Dictionary<string, Entry> entries = new(StringComparer.Ordinal);

    public UserCorrections(string? file = null)
    {
        this.file = file;
        if (file is null || !File.Exists(file)) return;
        try
        {
            foreach (var entry in JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(file)) ?? [])
                if (Key(entry.Source) is { Length: > 0 } key && entry.Translation.Length > 0) entries[key] = entry;
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException) { }
    }

    public int Count { get { lock (gate) return entries.Count; } }

    public bool TryGet(string source, out string translation)
    {
        lock (gate)
        {
            if (entries.TryGetValue(Key(source), out var entry)) { translation = entry.Translation; return true; }
        }
        translation = "";
        return false;
    }

    /// <summary>Düzeltmeyi kaydeder; çeviri boşsa düzeltme silinir (motorun çevirisine dönülür).</summary>
    public void Set(string source, string translation)
    {
        var key = Key(source);
        if (key.Length == 0) return;
        lock (gate)
        {
            if (translation.Trim().Length == 0) entries.Remove(key);
            else entries[key] = new Entry(source.Trim(), translation.Trim(), DateTime.UtcNow);
            Save();
        }
    }

    private void Save()
    {
        if (file is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var temporary = file + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(entries.Values.OrderBy(e => e.Date).ToList(),
                new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            File.Move(temporary, file, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Karşılaştırma anahtarı: küçük harf, yalnız harf/rakam/kesme işareti, tek boşluk.</summary>
    internal static string Key(string text)
    {
        var builder = new StringBuilder(text.Length);
        var space = false;
        foreach (var c in text.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c) || c is '\'' or '’')
            {
                if (space && builder.Length > 0) builder.Append(' ');
                builder.Append(c == '’' ? '\'' : c);
                space = false;
            }
            else space = true;
        }
        return builder.ToString();
    }
}

/// <summary>
/// Okuma hattının çevirmeni: önce kullanıcının düzeltmelerine bakar, yoksa asıl çevirmene gider. Düzeltilen satır tek
/// cümle olarak seslendirilir (konuşanı hat ekler).
/// </summary>
public sealed class CorrectedTranslator(ITextTranslator inner, UserCorrections corrections) : ITextTranslator
{
    private (string Source, string Translation)? lastCorrected;

    public async Task<string> TranslateAsync(string text, CancellationToken cancellationToken = default)
    {
        if (corrections.TryGet(text, out var translation))
        {
            lastCorrected = (text, translation);
            return translation;
        }
        return await inner.TranslateAsync(text, cancellationToken).ConfigureAwait(false);
    }

    public IReadOnlyList<SpokenLine> SpokenLines(string text) =>
        lastCorrected is { } hit && hit.Source == text ? [new SpokenLine(text, hit.Translation)] : inner.SpokenLines(text);

    public bool Prefetches => inner.Prefetches;

    public void Prefetch(string text)
    {
        if (!corrections.TryGet(text, out _)) inner.Prefetch(text);
    }

    public bool TranslatesTogether => inner.TranslatesTogether;

    public void NoteSpeaker(string name) => inner.NoteSpeaker(name);

    public Task<IReadOnlyList<string>> TranslateAllAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken = default) =>
        inner.TranslateAllAsync(texts, cancellationToken);
}
