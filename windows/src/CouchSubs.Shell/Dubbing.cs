// SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Text.Json.Serialization;
using CouchSubs.Core;
using CouchSubs.Core.Dubbing;

namespace CouchSubs.Shell;

/// <summary>Dublajın nereden çalınacağı.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DubbingOutput>))]
public enum DubbingOutput
{
    /// <summary>TV uygulaması çalar; ses oyunun sesiyle aynı hoparlörden gelir.</summary>
    Tv,
    /// <summary>Bilgisayarın hoparlörü ya da kulaklığı.</summary>
    Computer,
}

/// <summary>Seslendirme motoru.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DubbingEngine>))]
public enum DubbingEngine
{
    /// <summary>pocket-tts: doğal sesler, bir kez indirilir; işlemciye yük, cümle başına bir iki saniye.</summary>
    Natural,
    /// <summary>Windows'un kendi Türkçe sesi: indirme yok, anında konuşur, daha mekanik.</summary>
    Fast,
    /// <summary>Google Cloud Text-to-Speech, Chirp 3 HD: en doğal Türkçe, 30 ses; internet ve kullanıcının API anahtarı gerekir.</summary>
    Google,
    /// <summary>Yerel OmniVoice (NVIDIA ekran kartında, ilk kullanımda kurulur): bedava, internetsiz, tasarlanmış sesler.</summary>
    Local,
}

public sealed record DubbingSettings
{
    /// <summary>ViceDub'ın asıl işi dublaj: ilk açılışta açık (ses motoru kurulana dek yalnız altyazı gösterilir).</summary>
    public bool Enabled { get; init; } = true;
    /// <summary>ViceDub'da varsayılan yerel motor; bu bilgisayarda yoksa (NVIDIA yok) Pocket'le konuşulur.</summary>
    public DubbingEngine Engine { get; init; } = DubbingEngine.Local;
    /// <summary>ViceDub'da ses bilgisayardan çıkar (TV yok).</summary>
    public DubbingOutput Output { get; init; } = DubbingOutput.Computer;
    public VoiceCast Cast { get; init; } = new();
    /// <summary>Google Chirp seslerinin karakter dağıtımı (Google motorunda kullanılır).</summary>
    public ChirpCast GoogleCast { get; init; } = new();
    /// <summary>Yerel OmniVoice seslerinin karakter dağıtımı (yerel motorda kullanılır).</summary>
    public OmniCast LocalCast { get; init; } = new();
    /// <summary>Yerel motorun adım sayısı: 16 hızlı (~0,6 sn/cümle, varsayılan), 32 kaliteli (~1,2 sn/cümle).</summary>
    public int LocalSteps { get; init; } = 16;
    /// <summary>Yalnız konuşmacı adı olan satırlar seslendirilir (oyunun ekran ipuçları okunmaz).</summary>
    public bool OnlyNamedSpeakers { get; init; } = true;
}

/// <summary>Seslendirme motoru (gerçekte uygulamayla gelen pocket-tts, bkz. <see cref="PocketTtsServer"/>).</summary>
public interface ISpeechSynthesizer : IAsyncDisposable
{
    Task StartAsync(CancellationToken cancellationToken = default);
    Task<SpeechAudio> SynthesizeAsync(string text, Uri voice, CancellationToken cancellationToken = default);
}

/// <summary>
/// Satırı kendisi hazırlayan motor (Google): Pocket TTS'e özgü hazırlık (küçük harf, duygu etiketi) yerine özgün Türkçeyi
/// seslendirir; yedek motora hazırlanmış metni verir.
/// </summary>
public interface ILineSynthesizer
{
    Task<SpeechAudio> SynthesizeLineAsync(string turkish, string prepared, Uri voice, CancellationToken cancellationToken = default);
}

/// <summary>Motorun kullanıcıya göstereceği kısa uyarılar (ör. "Google yanıt vermedi, yedek ses kullanıldı").</summary>
public interface IDubbingNotices
{
    event Action<string>? Notice;
}

/// <summary>Bilgisayardan ses çalar.</summary>
public interface IAudioOutput
{
    void Play(byte[] wav);
    void Stop();
}

/// <summary>Dublaj modeli: kurulu mu, indir, seslerin dosyaları, motor oluştur.</summary>
public interface IDubbingModel
{
    bool IsInstalled { get; }
    long DownloadBytes { get; }
    Task DownloadAsync(IProgress<double> progress, CancellationToken cancellationToken);
    byte[] VoiceFile(DubbingVoice voice);
    ISpeechSynthesizer CreateSynthesizer();
}

/// <summary>Ses motoru indirilirken kalan boyut ve tahmini süre. Kurulum kodu yazar, arayüz okur.</summary>
public sealed record VoiceInstallStatus(double Fraction, long RemainingBytes, TimeSpan? Eta)
{
    public static VoiceInstallStatus? Current { get; set; }

    /// <summary>"Kalan 3.2 GB · yaklaşık 12 dk". İlerleme henüz ölçülemiyorsa null.</summary>
    public static string? Format(VoiceInstallStatus? status)
    {
        if (status is null || status.Fraction <= 0.01) return null;
        var remaining = Math.Max(0, status.RemainingBytes);
        var size = remaining >= 1_000_000_000
            ? $"{(remaining / 1_000_000_000d).ToString("0.0", CultureInfo.InvariantCulture)} GB"
            : $"{Math.Max(1, remaining / 1_000_000).ToString(CultureInfo.InvariantCulture)} MB";
        var eta = status.Eta is { } time && time.TotalSeconds >= 5
            ? time.TotalMinutes >= 1
                ? $" · yaklaşık {(int)Math.Ceiling(time.TotalMinutes)} dk"
                : $" · yaklaşık {(int)Math.Ceiling(time.TotalSeconds)} sn"
            : "";
        return $"Kalan {size}{eta}";
    }

    /// <summary>Bilinen ağ ve disk hatalarını tek cümle Türkçeye çevirir; tanınmayan metin log yolu ile kalır.</summary>
    public static string FriendlyFailure(string raw, string log)
    {
        if (IsDiskFull(raw)) return "Diskte yer kalmadı: ses motoru için yaklaşık 8 GB boş alan açıp yeniden dene.";
        if (IsTransientNetwork(raw)) return "İndirme yarıda kaldı: interneti kontrol et. VPN açıksa kapatıp yeniden dene.";
        return $"Ses motoru kurulamadı: {raw} (ayrıntı: {log})";
    }

    public static bool IsDiskFull(string text)
    {
        var lower = text.ToLowerInvariant();
        return lower.Contains("no space") || lower.Contains("not enough space") || lower.Contains("disk full")
            || lower.Contains("errno 28") || lower.Contains("yetersiz disk") || lower.Contains("there is not enough space");
    }

    public static bool IsTransientNetwork(string text)
    {
        if (IsDiskFull(text)) return false;
        var lower = text.ToLowerInvariant();
        return lower.Contains("connection") || lower.Contains("timeout") || lower.Contains("timed out")
            || lower.Contains("network") || lower.Contains("unreachable") || lower.Contains("name resolution")
            || lower.Contains("getaddrinfo") || lower.Contains("connectionerror") || lower.Contains("urlerror")
            || lower.Contains("max retries") || lower.Contains("temporary failure") || lower.Contains("reset by peer")
            || lower.Contains("ssl") || lower.Contains("tls");
    }
}

/// <summary>
/// Çevrilen cümleleri sırayla seslendirir (Mac: Dubber.swift). Bir cümle çalarken sonrakiler hazırlanır. Yeni altyazı çalan
/// cümleyi kesmez: cümleler sıraya girer, sıra uzarsa ses perdesi bozulmadan hızlanır, çok geride kalan eski cümle atlanır
/// ki ses altyazının çok gerisinde kalmasın.
/// </summary>
public sealed class Dubber(IDubbingModel model, IAudioOutput audio, Func<SubtitleServer> server, Func<int> serverPort, Action<Action> post)
    : IAsyncDisposable
{
    /// <summary>
    /// Bekleyen en çok cümle: fazlası eskiden başlayarak atlanır. 3 iken çok cümleli tek altyazı gelince ilk cümle hiç
    /// denenmeden atılıyordu (dün gece 112 cümle); geride kalan cümleyi asıl ayıklayan <see cref="MaxLag"/>.
    /// </summary>
    public const int Backlog = 6;
    /// <summary>
    /// Aynı konuşanın aynı cümlesi bu süre içinde yeniden gelirse okunmaz (süre her gelişte yenilenir). Altyazı kalkıp
    /// geri gelince ya da OCR aynı satırı çöple birlikte yeniden okuyunca cümle iki üç kez seslendiriliyordu.
    /// </summary>
    public TimeSpan RepeatWindow { get; set; } = TimeSpan.FromSeconds(20);
    private const string PreviewText = "Merhaba, oyundaki karakterleri Türkçe seslendireceğim.";

    private readonly object gate = new();
    private readonly Queue<(SpokenLine Line, PreviewVoice? Preview)> queue = new();
    /// <summary>Seslendirilmiş, çalınmayı bekleyen cümleler (sırayla).</summary>
    private readonly Queue<Ready> ready = new();
    /// <summary>Son seslendirilen cümleler (konuşan + sadeleşmiş metin → son geliş anı): tekrar okumayı önler.</summary>
    private readonly Dictionary<string, long> recent = new();
    /// <summary>Cümlenin dublaja geldiği an: günlüğe "altyazı → ses hazır" süresi yazılır (gecikme ölçümü).</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<SpokenLine, System.Runtime.CompilerServices.StrongBox<long>> arrived = new();
    private ISpeechSynthesizer? synthesizer;
    /// <summary>Seslendirme döngüsü çalışıyor (motor aynı anda tek cümle üretir).</summary>
    private bool synthesizing;
    /// <summary>Şu an motorda üretilen bir cümle var.</summary>
    private bool rendering;
    /// <summary>Çalma döngüsü çalışıyor.</summary>
    private bool playing;
    private int generation;
    private int Generation { get { lock (gate) return generation; } }
    /// <summary>Kuşağın iptali: dublaj durunca (ya da "Dinle"ye basılınca) motordaki iş de kesilir.</summary>
    private CancellationTokenSource stale = new();
    private SubtitleServer? publishedOn;

    public VoiceCast Cast { get; set; } = new();
    /// <summary>Google ya da yerel motorda adlı seslerin dağıtımı; null ise <see cref="Cast"/> kullanılır.</summary>
    public INamedVoiceCast? NamedCast { get; set; }
    /// <summary>Yalnız konuşmacı adı olan satırlar seslendirilir: oyunun ekran ipuçları ("Atışını yap") okunmaz, diyaloğu kesmez.</summary>
    public bool OnlyNamedSpeakers { get; set; }
    public DubbingOutput Output { get; set; } = DubbingOutput.Tv;
    /// <summary>Sıradaki cümle bundan eskiyse ve arkasında daha yenisi bekliyorsa atlanır (dublaj oyunun çok gerisinde kalmasın).</summary>
    public TimeSpan MaxLag { get; set; } = TimeSpan.FromSeconds(6);
    /// <summary>Yeni bir karaktere ses verildi; ayarlara kaydedilir (arayüz iş parçacığında).</summary>
    public event Action<VoiceCast>? CastChanged;
    /// <summary>Google ya da yerel motorda yeni bir karaktere ses verildi; ayarlara kaydedilir (arayüz iş parçacığında).</summary>
    public event Action<INamedVoiceCast>? NamedCastChanged;
    public event Action<string>? Failed;

    /// <summary>"Dinle"de çalınacak ses: Pocket/Windows sesi ya da adlı ses (Google Chirp, yerel OmniVoice).</summary>
    private sealed record PreviewVoice(DubbingVoice Pocket, string? Named);

    /// <summary>Seslendirilmiş cümle: dublaja geliş anı (Stopwatch; deneme sesinde 0) çalma hızını belirler.</summary>
    private sealed record Ready(SpeechAudio Audio, bool Preview, long Arrived);

    /// <summary>Model yüklenir, ilk cümle beklemesin.</summary>
    public void Prepare()
    {
        PublishVoices();
        var engine = Synthesizer();
        _ = Task.Run(async () =>
        {
            try { await engine.StartAsync(); }
            catch (Exception error) { post(() => Failed?.Invoke(error.Message)); }
        });
    }

    public void Speak(IReadOnlyList<SpokenLine> lines)
    {
        // "[ikisi de güler]" gibi ses açıklamaları okunmaz; yalnız açıklamadan oluşan satır atlanır.
        lines = [.. lines.Select(line => line with { Turkish = SpeechNames.WithoutSoundTags(line.Turkish) })
                         .Where(line => line.Turkish.Any(char.IsLetter) && (!OnlyNamedSpeakers || line.Speaker is not null))];
        if (lines.Count == 0) return;
        PublishVoices();
        int number;
        var dropped = new List<SpokenLine>();
        var repeated = new List<SpokenLine>();
        lock (gate)
        {
            // Yeni altyazı çalan cümleyi kesmez (konuşma yarıda kalmasın): cümleler sıraya girer. Sıra uzarsa ses hızlanır
            // (PlayLoopAsync), çok geride kalan eski cümle atlanır (Next); sıra Backlog'u aşarsa en eskiler atılır.
            var now = System.Diagnostics.Stopwatch.GetTimestamp();
            if (recent.Count > 256)
                foreach (var old in recent.Where(entry => System.Diagnostics.Stopwatch.GetElapsedTime(entry.Value, now) > RepeatWindow).ToList())
                    recent.Remove(old.Key);
            foreach (var line in lines)
            {
                var key = RepeatKey(line);
                var again = recent.TryGetValue(key, out var seen) && System.Diagnostics.Stopwatch.GetElapsedTime(seen, now) < RepeatWindow;
                recent[key] = now;
                if (again)
                {
                    repeated.Add(line);
                    continue;
                }
                arrived.AddOrUpdate(line, new System.Runtime.CompilerServices.StrongBox<long>(now));
                queue.Enqueue((line, null));
            }
            while (queue.Count > Backlog) dropped.Add(queue.Dequeue().Line);
            number = generation;
            if (synthesizing || queue.Count == 0) number = -1;
            else synthesizing = true;
        }
        foreach (var line in repeated) SubtitleLog.Write($"Dublaj: az önce okundu, atlandı {SubtitleLog.Excerpt(line.Turkish, 40)}");
        foreach (var line in dropped) SubtitleLog.Write($"Dublaj: sıra doldu, atlandı {SubtitleLog.Excerpt(line.Turkish, 40)}");
        if (number >= 0) _ = Task.Run(() => SynthesizeLoopAsync(number));
    }

    /// <summary>Tekrar anahtarı: konuşan ve yalnız harf/rakamlardan oluşan küçük harfli metin ("Evet." ile "evet" aynı).</summary>
    private static string RepeatKey(SpokenLine line) =>
        (line.Speaker?.ToUpperInvariant() ?? "") + "|" + string.Concat(line.Turkish.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    /// <summary>Ayarlardaki "Dinle": deneme her zaman bilgisayardan çalar, kullanıcı o an bilgisayarın başında.</summary>
    public void Preview(DubbingVoice voice)
    {
        Stop();
        PublishVoices();
        int number;
        lock (gate)
        {
            queue.Enqueue((new SpokenLine("Listen.", PreviewText), new PreviewVoice(voice, null)));
            synthesizing = true;
            number = generation;
        }
        _ = Task.Run(() => SynthesizeLoopAsync(number));
    }

    /// <summary>Adlı bir sesi (Google Chirp, yerel OmniVoice) dinletir (ayarlardaki "Dinle").</summary>
    public void Preview(string voice)
    {
        Stop();
        PublishVoices();
        int number;
        var fallback = NamedCast?.FallbackFor(voice) ?? ChirpVoices.Fallback(voice);
        lock (gate)
        {
            queue.Enqueue((new SpokenLine("Listen.", PreviewText), new PreviewVoice(fallback, voice)));
            synthesizing = true;
            number = generation;
        }
        _ = Task.Run(() => SynthesizeLoopAsync(number));
    }

    public void Stop()
    {
        lock (gate)
        {
            queue.Clear();
            ready.Clear();
            recent.Clear();
            synthesizing = rendering = playing = false;
            NextGeneration();
        }
        audio.Stop();
        server().StopSpeech();
    }

    /// <summary>Yeni kuşak (kilit altında çağrılır): önceki kuşağın motordaki işleri iptal edilir, döngüleri durur.</summary>
    private int NextGeneration()
    {
        stale.Cancel();
        stale.Dispose();
        stale = new CancellationTokenSource();
        return ++generation;
    }

    public async ValueTask DisposeAsync()
    {
        Stop();
        if (synthesizer is { } engine)
        {
            synthesizer = null;
            await engine.DisposeAsync();
        }
    }

    private ISpeechSynthesizer Synthesizer()
    {
        lock (gate)
        {
            if (synthesizer is not null) return synthesizer;
            synthesizer = model.CreateSynthesizer();
            // Google yanıt vermeyip yedek sese düşünce kullanıcı kısa bir uyarı görür.
            if (synthesizer is IDubbingNotices notices) notices.Notice += message => post(() => Failed?.Invoke(message));
            return synthesizer;
        }
    }

    /// <summary>
    /// Sıradaki cümleleri tek tek seslendirir (motor aynı anda tek cümle üretir) ve hazır olanı çalma sırasına koyar; çalma
    /// sürerken sonrakiler hazırlanır, böylece cümleler arasında motor beklenmez.
    /// </summary>
    private async Task SynthesizeLoopAsync(int number)
    {
        while (true)
        {
            var job = Next(number);
            if (job is null)
            {
                lock (gate)
                {
                    if (number != generation) return;
                    // Bu arada yeni cümle geldiyse döngü sürer (Speak, döngü çalışırken yenisini başlatmaz).
                    if (queue.Count > 0) continue;
                    synthesizing = false;
                    return;
                }
            }
            var result = await job;
            bool start;
            lock (gate)
            {
                if (number != generation) return;
                rendering = false;
                // Bir cümle seslendirilemediyse sıradakilerle sürer.
                if (result is null) continue;
                ready.Enqueue(result);
                start = !playing;
                playing = true;
            }
            if (start) _ = Task.Run(() => PlayLoopAsync(number));
        }
    }

    /// <summary>Hazır cümleleri sırayla, sonuna kadar çalar. Arkada bekleyen cümle varsa ya da geç kalındıysa ses hızlanır.</summary>
    private async Task PlayLoopAsync(int number)
    {
        while (true)
        {
            Ready item;
            int behind;
            lock (gate)
            {
                if (number != generation) return;
                if (ready.Count == 0) { playing = false; return; }
                item = ready.Dequeue();
                behind = ready.Count + queue.Count + (rendering ? 1 : 0);
            }
            var late = item.Arrived == 0 ? TimeSpan.Zero : System.Diagnostics.Stopwatch.GetElapsedTime(item.Arrived);
            var rate = item.Preview ? 1.0 : Tempo(behind, late);
            var speech = item.Audio;
            if (rate > 1.0)
            {
                speech = speech.Faster(rate);
                SubtitleLog.Write($"Dublaj: arkada {behind} cümle, {late.TotalMilliseconds:0} ms geç, {rate:0.00} kat hızlı");
            }
            await PlayAsync(speech, item.Preview ? DubbingOutput.Computer : Output);
        }
    }

    /// <summary>Çalma hızı: arkada cümle yoksa ve geç kalınmadıysa normal; bir cümle bekliyorsa 1,12; daha çoksa 1,25 kat.</summary>
    public static double Tempo(int behind, TimeSpan late) =>
        behind >= 2 || late > TimeSpan.FromSeconds(4) ? 1.25
        : behind == 1 || late > TimeSpan.FromSeconds(2.5) ? 1.12
        : 1.0;

    private TimeSpan Late(SpokenLine line) =>
        arrived.TryGetValue(line, out var since) ? System.Diagnostics.Stopwatch.GetElapsedTime(since.Value) : TimeSpan.Zero;

    private Task<Ready?>? Next(int number)
    {
        SpokenLine? line = null;
        PreviewVoice? preview = null;
        CancellationToken token = default;
        long since = 0;
        var skipped = new List<SpokenLine>();
        lock (gate)
        {
            // Geç başlayan eski döngü yeni altyazının cümlesini alıp atmasın.
            if (number != generation) return null;
            // Çok geride kalan cümle, arkasında daha yenisi bekliyorsa atlanır.
            while (queue.Count > 1 && queue.Peek().Preview is null && Late(queue.Peek().Line) > MaxLag) skipped.Add(queue.Dequeue().Line);
            if (queue.Count > 0)
            {
                (line, preview) = queue.Dequeue();
                token = stale.Token;
                if (preview is null && arrived.TryGetValue(line, out var box)) since = box.Value;
                rendering = true;
            }
        }
        foreach (var old in skipped) SubtitleLog.Write($"Dublaj: geç kaldı, atlandı {SubtitleLog.Excerpt(old.Turkish, 40)}");
        if (line is null) return null;
        DubbingVoice voice;
        string? named = null;
        if (preview is { } chosen)
        {
            voice = chosen.Pocket;
            named = chosen.Named;
        }
        else if (NamedCast is { } cast)
        {
            bool assigned;
            INamedVoiceCast? copy = null;
            lock (gate)
            {
                named = cast.VoiceFor(line, out assigned);
                if (assigned) copy = cast.CopyCast();
            }
            voice = cast.FallbackFor(named);
            if (copy is not null) post(() => NamedCastChanged?.Invoke(copy));
        }
        else
        {
            bool assigned;
            VoiceCast? copy = null;
            lock (gate)
            {
                voice = Cast.VoiceFor(line, out assigned);
                if (assigned) copy = Cast.Copy();
            }
            if (copy is not null) post(() => CastChanged?.Invoke(copy));
        }
        // Oyundaki İngilizce adlar Türkçe okunuşuyla seslendirilir ("Lucia" → "Lusiya"); altyazı değişmez.
        var turkish = SpeechNames.Respell(line.Turkish);
        var text = SpeechText.Prepare(turkish, SpeechEmotions.Guess(line.English));
        // Pocket sesinin adresi; adlı seslerde (Google, yerel) sesin adı adresin sonuna eklenir ("…/male_1.wav#Orus").
        // Motor yanıt vermezse yedek motor adresin kendisiyle (aynı cinsiyetten Pocket sesiyle) okur.
        var url = new Uri($"http://127.0.0.1:{serverPort()}/voices/{voice.FileName()}.wav" + (named is null ? "" : "#" + named));
        var engine = Synthesizer();
        return Task.Run<Ready?>(async () =>
        {
            try
            {
                var speech = engine is ILineSynthesizer lines
                    ? await lines.SynthesizeLineAsync(turkish, text, url, token)
                    : await engine.SynthesizeAsync(text, url, token);
                if (since != 0)
                    SubtitleLog.Write($"Dublaj: ses hazır {System.Diagnostics.Stopwatch.GetElapsedTime(since).TotalMilliseconds:0} ms " +
                                      $"({named ?? voice.FileName()}) {SubtitleLog.Excerpt(turkish, 40)}");
                return new Ready(speech.Tightened(), preview is not null, since);
            }
            // Dublaj durduruldu: cümle sessizce bırakılır.
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return null;
            }
            // Ses motoru açılıyor: cümle beklemeden atlanır (uyarı gösterilmez).
            catch (SpeechEngineStartingException)
            {
                SubtitleLog.Write($"Dublaj: ses motoru hazırlanıyor, atlandı {SubtitleLog.Excerpt(turkish, 40)}");
                return null;
            }
            // Motor ne olursa olsun (pocket-tts, Windows sesi) bir cümlenin hatası dublajı durdurmaz.
            catch (Exception error)
            {
                post(() => Failed?.Invoke(error.Message));
                return null;
            }
        });
    }

    private async Task PlayAsync(SpeechAudio speech, DubbingOutput output)
    {
        var wav = speech.ToWav();
        var milliseconds = (int)(speech.Duration * 1000);
        if (output == DubbingOutput.Tv)
        {
            server().SendSpeech(wav, milliseconds);
            // TV sesi ağdan alıp çalmaya biraz geç başlar; sıradaki cümle bunu kesmesin.
            await Task.Delay(milliseconds + 250);
        }
        else
        {
            audio.Play(wav);
            await Task.Delay(milliseconds + 60);
        }
    }

    /// <summary>pocket-tts sesleri altyazı sunucusundan alır (<c>/voices/&lt;ad&gt;.wav</c>).</summary>
    private void PublishVoices()
    {
        var current = server();
        if (ReferenceEquals(publishedOn, current) || !model.IsInstalled) return;
        foreach (var voice in DubbingVoices.All)
        {
            // Windows sesinin örnek dosyası yok; ses türü adresin adından anlaşılır.
            var file = model.VoiceFile(voice);
            if (file.Length > 0) current.Publish(file, $"/voices/{voice.FileName()}.wav");
        }
        publishedOn = current;
    }
}
