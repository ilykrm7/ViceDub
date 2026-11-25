// SPDX-License-Identifier: AGPL-3.0-only

using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CouchSubs.Core;
using CouchSubs.Core.Dubbing;

namespace CouchSubs.Shell;

public enum GoogleTtsState { Valid, Invalid, Forbidden, QuotaExceeded, Unreachable }

/// <summary>Anahtar denemesinin sonucu; <paramref name="ChirpVoices"/>: Türkçe Chirp 3 HD ses sayısı.</summary>
public sealed record GoogleTtsTest(GoogleTtsState State, string Message, int ChirpVoices = 0);

public sealed class GoogleTtsException(string message, GoogleTtsState state) : Exception(message)
{
    public GoogleTtsState State { get; } = state;
}

/// <summary>Adlı seslerle cümle seslendiren motor (Google Chirp, yerel OmniVoice).</summary>
public interface ISpeechBackend
{
    /// <summary>Uyarılarda görünen ad ("Google", "Yerel ses").</summary>
    string DisplayName { get; }
    /// <summary>Önbellek anahtarına giren ses kimliği: ses ya da ayarı değişince eski kayıtlar karışmaz.</summary>
    string CacheIdentity(string voice);
    /// <summary>Motoru hazırlar (yerel sunucuyu açar, modeli yükler); Google'da bir şey yapmaz.</summary>
    Task StartAsync(CancellationToken cancellationToken = default);
    /// <summary>Metni <paramref name="voice"/> ile seslendirir; WAV baytları döner.</summary>
    Task<byte[]> SynthesizeAsync(string text, string voice, CancellationToken cancellationToken = default);
}

/// <summary>OmniVoice: adım ve hız istekle değişir; önbellek anahtarı da buna göre ayrılır.</summary>
public interface IPacedSpeech : ISpeechBackend
{
    string CacheIdentity(string voice, SpeechPace pace);
    Task<byte[]> SynthesizeAsync(string text, string voice, SpeechPace pace, CancellationToken cancellationToken = default);
}

/// <summary>2–3 cümleyi tek üretimde ister. Olmazsa null; çağıran tek tek gider.</summary>
public interface IBatchSpeech
{
    Task<IReadOnlyList<byte[]>?> SynthesizeBatchAsync(IReadOnlyList<(string Text, string Voice, SpeechPace Pace)> items, CancellationToken cancellationToken = default);
}

/// <summary>
/// Google Cloud Text-to-Speech REST istemcisi (v1 <c>text:synthesize</c>). Anahtar <c>x-goog-api-key</c> başlığıyla gider,
/// adrese yazılmaz. Ses 24 kHz, 16 bit PCM WAV olarak döner.
/// </summary>
public sealed class GoogleTtsClient(HttpClient http, Func<string?> key) : ISpeechBackend
{
    public string DisplayName => "Google";
    public string CacheIdentity(string voice) => $"{ChirpVoices.FullName(voice)}|{SampleRate}";
    public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public static readonly Uri SynthesizeUrl = new("https://texttospeech.googleapis.com/v1/text:synthesize");
    public static readonly Uri VoicesUrl = new($"https://texttospeech.googleapis.com/v1/voices?languageCode={ChirpVoices.LanguageCode}");
    public const int SampleRate = 24000;

    /// <summary>Metni <paramref name="voice"/> ("Orus" ya da tam adı) ile seslendirir; WAV baytları döner.</summary>
    public async Task<byte[]> SynthesizeAsync(string text, string voice, CancellationToken cancellationToken = default)
    {
        var apiKey = key()?.Trim();
        if (string.IsNullOrEmpty(apiKey)) throw new GoogleTtsException("Google API anahtarı girilmemiş", GoogleTtsState.Invalid);
        var body = new JsonObject
        {
            ["input"] = new JsonObject { ["text"] = text },
            ["voice"] = new JsonObject { ["languageCode"] = ChirpVoices.LanguageCode, ["name"] = ChirpVoices.FullName(voice) },
            ["audioConfig"] = new JsonObject { ["audioEncoding"] = "LINEAR16", ["sampleRateHertz"] = SampleRate },
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, SynthesizeUrl)
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("x-goog-api-key", apiKey);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) throw Error(response.StatusCode, json);
        var audio = JsonNode.Parse(json)?["audioContent"]?.GetValue<string>();
        if (string.IsNullOrEmpty(audio)) throw new GoogleTtsException("Google boş ses döndürdü", GoogleTtsState.Unreachable);
        return EnsureWav(Convert.FromBase64String(audio), SampleRate);
    }

    /// <summary>Anahtarı Türkçe ses listesini isteyerek dener ("Kaydet ve dene").</summary>
    public static async Task<GoogleTtsTest> TestAsync(HttpClient http, string key, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, VoicesUrl);
            request.Headers.Add("x-goog-api-key", key.Trim());
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var error = Error(response.StatusCode, json);
                return new GoogleTtsTest(error.State, error.Message);
            }
            var count = JsonNode.Parse(json)?["voices"]?.AsArray()
                .Count(voice => voice?["name"]?.GetValue<string>().StartsWith(ChirpVoices.Prefix, StringComparison.Ordinal) == true) ?? 0;
            return new GoogleTtsTest(GoogleTtsState.Valid, $"Anahtar çalışıyor: {count} Türkçe Chirp 3 HD sesi var.", count);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new GoogleTtsTest(GoogleTtsState.Unreachable, "Google'a ulaşılamadı: " + error.Message);
        }
    }

    /// <summary>Google'ın hata yanıtından kısa, Türkçe bir açıklama.</summary>
    internal static GoogleTtsException Error(HttpStatusCode status, string body)
    {
        string? detail = null;
        string? reason = null;
        try
        {
            var error = JsonNode.Parse(body)?["error"];
            detail = error?["message"]?.GetValue<string>();
            reason = error?["details"]?.AsArray().Select(item => item?["reason"]?.GetValue<string>()).FirstOrDefault(item => item is not null);
        }
        catch (Exception parse) when (parse is JsonException or InvalidOperationException) { }
        var suffix = detail is null ? "" : $" ({(detail.Length > 160 ? detail[..160] + "…" : detail)})";
        return status switch
        {
            HttpStatusCode.Unauthorized => new("Google anahtarı kabul etmedi; Text-to-Speech için bir API anahtarı (AIza…) gerekir" + suffix, GoogleTtsState.Invalid),
            HttpStatusCode.BadRequest when reason is "API_KEY_INVALID" => new("Google API anahtarı geçersiz" + suffix, GoogleTtsState.Invalid),
            HttpStatusCode.Forbidden => new("Anahtarın Text-to-Speech izni yok: API etkin değil, faturalandırma kapalı ya da anahtar kısıtlı" + suffix, GoogleTtsState.Forbidden),
            HttpStatusCode.TooManyRequests => new("Google kotası doldu, biraz sonra tekrar denenecek" + suffix, GoogleTtsState.QuotaExceeded),
            _ => new($"Google hata verdi: {(int)status}" + suffix, GoogleTtsState.Unreachable),
        };
    }

    /// <summary>LINEAR16 yanıtı normalde WAV başlıklıdır; başlıksız gelirse 16 bit tek kanal başlığı eklenir.</summary>
    public static byte[] EnsureWav(byte[] audio, int sampleRate)
    {
        if (audio.Length >= 12 && audio.AsSpan(0, 4).SequenceEqual("RIFF"u8)) return audio;
        var wav = new byte[44 + audio.Length];
        var span = wav.AsSpan();
        "RIFF"u8.CopyTo(span);
        BinaryPrimitives.WriteInt32LittleEndian(span[4..], 36 + audio.Length);
        "WAVEfmt "u8.CopyTo(span[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(span[20..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(span[22..], 1);
        BinaryPrimitives.WriteInt32LittleEndian(span[24..], sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(span[28..], sampleRate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(span[32..], 2);
        BinaryPrimitives.WriteInt16LittleEndian(span[34..], 16);
        "data"u8.CopyTo(span[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[40..], audio.Length);
        audio.CopyTo(span[44..]);
        return wav;
    }
}

/// <summary>
/// Adlı seslerle seslendirme (Google Chirp, yerel OmniVoice). Ses adresin sonundaki addan okunur ("…/voices/male_1.wav#Orus").
/// Her (ses, metin) diske yazılır; aynı satır bir daha motora gitmez. Motor hata verir ya da süre içinde yanıt vermezse
/// satır yedek motorla (Pocket TTS, adresin kendisindeki aynı cinsiyetten sesle) okunur ve kısa bir uyarı verilir.
/// </summary>
public sealed class CachedSpeechSynthesizer : ISpeechSynthesizer, ILineSynthesizer, IDubbingNotices
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(3);

    private readonly ISpeechBackend client;
    private readonly string? cacheDirectory;
    private readonly Lazy<ISpeechSynthesizer?> fallback;
    private readonly TimeSpan timeout;
    private readonly bool fallbackOnTimeout;
    private readonly object gate = new();
    private Task? fallbackStart;

    public event Action<string>? Notice;

    /// <summary>OmniVoice hızı modelde uygulanır; çalarken bir daha esnetilmez.</summary>
    public bool AppliesPace => client is IPacedSpeech;

    /// <param name="fallback">Yedek motoru oluşturur (Pocket TTS); yoksa null döner ve hata satırı atlatır.</param>
    /// <param name="fallbackOnTimeout">
    /// false: süre aşımında yedeğe düşülmez, satır atlanır (yerel motor: Pocket aynı bilgisayarda çalışıp yükü artırırdı); yedek
    /// yalnız motor hata verince (sunucu kapalı vb.) kullanılır ve önceden ısıtılmaz.
    /// </param>
    public CachedSpeechSynthesizer(ISpeechBackend client, string? cacheDirectory, Func<ISpeechSynthesizer?>? fallback = null, TimeSpan? timeout = null,
                                   bool fallbackOnTimeout = true)
    {
        this.fallbackOnTimeout = fallbackOnTimeout;
        this.client = client;
        this.cacheDirectory = cacheDirectory;
        this.fallback = new Lazy<ISpeechSynthesizer?>(() => fallback?.Invoke());
        this.timeout = timeout ?? DefaultTimeout;
    }

    /// <summary>
    /// Önbelleğin üst sınırı: oynadıkça büyümesin (dört günde ~330 MB olmuştu). Aşılınca en uzun süredir çalınmayan
    /// kayıtlar silinir; silinen satır yeniden gelirse bir kez daha üretilir.
    /// </summary>
    public const long CacheLimitBytes = 300L * 1024 * 1024;

    /// <summary>Motor hazırlanır (yerel sunucu açılır); yedek motor arka planda ısınır ki gerekirse beklemesin.</summary>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (fallbackOnTimeout) _ = StartFallback();
        if (cacheDirectory is { } directory) _ = Task.Run(() => TrimCache(directory, CacheLimitBytes), CancellationToken.None);
        await client.StartAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Önbellek <paramref name="limitBytes"/>'ı aşıyorsa en eski kayıtları sınırın dörtte üçüne inene dek siler.</summary>
    public static void TrimCache(string directory, long limitBytes)
    {
        try
        {
            if (!Directory.Exists(directory)) return;
            var files = new DirectoryInfo(directory)
                .EnumerateFiles("*.wav", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
                .ToList();
            var total = files.Sum(file => file.Length);
            if (total <= limitBytes) return;
            var target = limitBytes * 3 / 4;
            foreach (var file in files.OrderBy(file => file.LastWriteTimeUtc))
            {
                if (total <= target) break;
                try
                {
                    var length = file.Length; // silindikten sonra okunamaz
                    file.Delete();
                    total -= length;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    public Task<SpeechAudio> SynthesizeAsync(string text, Uri voice, CancellationToken cancellationToken = default) =>
        SynthesizeLineAsync(text, text, voice, cancellationToken);

    public Task<SpeechAudio> SynthesizeLineAsync(string turkish, string prepared, Uri voice, CancellationToken cancellationToken = default) =>
        SynthesizeLineAsync(turkish, prepared, voice, default, cancellationToken);

    public async Task<SpeechAudio> SynthesizeLineAsync(string turkish, string prepared, Uri voice, SpeechPace pace, CancellationToken cancellationToken = default)
    {
        var chirp = Uri.UnescapeDataString(voice.Fragment.TrimStart('#'));
        var text = Clean(turkish);
        if (chirp.Length == 0 || text.Length == 0) return await Fallback(prepared, voice, "ses seçilmedi", cancellationToken).ConfigureAwait(false);

        var cached = CachePath(chirp, text, pace);
        if (cached is not null && File.Exists(cached))
        {
            try
            {
                var audio = SpeechAudio.FromWav(await File.ReadAllBytesAsync(cached, cancellationToken).ConfigureAwait(false));
                // Çalınan kayıt "yeni" sayılır: önbellek kırpılırken sık gelen satırlar kalır.
                try { File.SetLastWriteTimeUtc(cached, DateTime.UtcNow); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                return audio;
            }
            catch (InvalidDataException) { TryDelete(cached); }
        }

        // İstek süre dolunca kesilmez, yalnız beklenmez: geç gelen ses yine önbelleğe yazılır (satır tekrar gelirse hazır).
        var request = client is IPacedSpeech paced && pace.Steps > 0
            ? paced.SynthesizeAsync(text, chirp, pace, cancellationToken)
            : client.SynthesizeAsync(text, chirp, cancellationToken);
        try
        {
            var wav = await request.WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
            var audio = SpeechAudio.FromWav(wav);
            if (cached is not null) Save(cached, wav);
            return audio;
        }
        catch (TimeoutException)
        {
            _ = request.ContinueWith(late =>
            {
                if (late.IsCompletedSuccessfully && cached is not null) Save(cached, late.Result);
                else _ = late.Exception; // gözlenmemiş hata kalmasın
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            var reason = $"{timeout.TotalSeconds:0.#} sn içinde yanıt vermedi";
            if (!fallbackOnTimeout)
            {
                SubtitleLog.Write($"Dublaj ({client.DisplayName}): {reason}, satır atlandı");
                throw new LocalTtsException($"{client.DisplayName}: {reason}, satır atlandı");
            }
            return await Fallback(prepared, voice, reason, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested && error is HttpRequestException or OperationCanceledException
                                          or GoogleTtsException or LocalTtsException or InvalidDataException or JsonException or FormatException
                                          or IOException or InvalidOperationException)
        {
            return await Fallback(prepared, voice, error.Message, cancellationToken).ConfigureAwait(false);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (fallback.IsValueCreated && fallback.Value is { } local) await local.DisposeAsync().ConfigureAwait(false);
        if (client is IAsyncDisposable disposable) await disposable.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>Aynı metin, aynı hız ve adım: tek dosya. Hız 1 ve adım motorun varsayılanıysa eski anahtar durur.</summary>
    internal string? CachePath(string chirp, string text, SpeechPace pace = default)
    {
        if (cacheDirectory is null) return null;
        var identity = client is IPacedSpeech paced && pace.Steps > 0 ? paced.CacheIdentity(chirp, pace) : client.CacheIdentity(chirp);
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{identity}|{text}")));
        return Path.Combine(cacheDirectory, hash[..2], hash + ".wav");
    }

    /// <summary>OmniVoice toplu üretim. Sunucu ya da kart yetmezse null.</summary>
    public async Task<IReadOnlyList<SpeechAudio>?> TryBatchAsync(IReadOnlyList<(string Text, string Voice, SpeechPace Pace)> items, CancellationToken cancellationToken = default)
    {
        if (client is not IBatchSpeech batch || items.Count < 2) return null;
        IReadOnlyList<byte[]>? wavs;
        try { wavs = await batch.SynthesizeBatchAsync(items, cancellationToken).ConfigureAwait(false); }
        catch (Exception error) when (error is HttpRequestException or LocalTtsException or InvalidDataException or JsonException)
        {
            SubtitleLog.Write($"Dublaj: toplu üretim olmadı, tek tek gidilecek ({error.Message})");
            return null;
        }
        if (wavs is null || wavs.Count != items.Count) return null;
        var audios = new SpeechAudio[items.Count];
        for (var i = 0; i < items.Count; i++)
        {
            audios[i] = SpeechAudio.FromWav(wavs[i]);
            var cached = CachePath(items[i].Voice, Clean(items[i].Text), items[i].Pace);
            if (cached is not null) Save(cached, wavs[i]);
        }
        return audios;
    }

    /// <summary>Google'a gidecek metin: Pocket'e özgü hazırlık yok, yalnız tipografi ve boşluklar düzelir.</summary>
    internal static string Clean(string turkish)
    {
        var text = turkish.Replace("…", "...").Replace('“', '"').Replace('”', '"').Replace('’', '\'');
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private async Task<SpeechAudio> Fallback(string prepared, Uri voice, string reason, CancellationToken cancellationToken)
    {
        SubtitleLog.Write($"Dublaj ({client.DisplayName}): {reason}");
        if (fallback.Value is not { } local) throw new GoogleTtsException($"{client.DisplayName} sesi alınamadı: " + reason, GoogleTtsState.Unreachable);
        Notice?.Invoke($"{client.DisplayName}: {reason}. Bu satır yedek sesle (Pocket TTS) okundu.");
        await (StartFallback() ?? Task.CompletedTask).ConfigureAwait(false);
        // Adresin sonundaki Chirp adı atılır; kalan adres aynı cinsiyetten Pocket sesidir.
        return await local.SynthesizeAsync(prepared, new Uri(voice.GetLeftPart(UriPartial.Query)), cancellationToken).ConfigureAwait(false);
    }

    private Task? StartFallback()
    {
        if (fallback.Value is not { } local) return null;
        lock (gate) return fallbackStart ??= StartSafelyAsync(local);
    }

    private static async Task StartSafelyAsync(ISpeechSynthesizer local)
    {
        try { await local.StartAsync().ConfigureAwait(false); }
        catch (Exception error) { SubtitleLog.Write("Dublaj: yedek ses (Pocket TTS) açılamadı: " + error.Message); }
    }

    private static void Save(string path, byte[] wav)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + "." + Environment.ProcessId + ".tmp";
            File.WriteAllBytes(temporary, wav);
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
