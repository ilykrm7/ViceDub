// SPDX-License-Identifier: AGPL-3.0-only

using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using CouchSubs.Core;
using CouchSubs.Core.Dubbing;
using Xunit;

namespace CouchSubs.Shell.Tests;

public class GoogleTtsTests : IDisposable
{
    private readonly string cache = Path.Combine(Path.GetTempPath(), "couchsubs-gtts-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(cache, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    /// <summary>Google'ın yerine geçen sahte sunucu: istekleri saklar, verilen yanıtı döner.</summary>
    private sealed class FakeGoogle(Func<HttpRequestMessage, string, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            lock (Requests) Requests.Add((request, body));
            return await respond(request, body);
        }

        public static FakeGoogle Speaking() => new((_, _) => Task.FromResult(Json(HttpStatusCode.OK,
            new JsonObject { ["audioContent"] = Convert.ToBase64String(Wav()) }.ToJsonString())));

        public static HttpResponseMessage Json(HttpStatusCode status, string json) =>
            new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    private sealed class FakeFallback : ISpeechSynthesizer
    {
        public List<(string Text, Uri Voice)> Calls { get; } = [];
        public int Started;
        public Task StartAsync(CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref Started);
            return Task.CompletedTask;
        }
        public Task<SpeechAudio> SynthesizeAsync(string text, Uri voice, CancellationToken cancellationToken = default)
        {
            lock (Calls) Calls.Add((text, voice));
            return Task.FromResult(new SpeechAudio(new float[480], 24000));
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    /// <summary>0,1 sn sessizlik, 24 kHz 16 bit WAV (Google'ın LINEAR16 yanıtı gibi başlıklı).</summary>
    private static byte[] Wav() => GoogleTtsClient.EnsureWav(new byte[4800], 24000);

    private static readonly Uri Voice = new("http://127.0.0.1:8787/voices/male_2.wav#Orus");

    private CachedSpeechSynthesizer Make(FakeGoogle google, FakeFallback? fallback = null, TimeSpan? timeout = null, string key = "test-key") =>
        new(new GoogleTtsClient(new HttpClient(google), () => key), cache, fallback is null ? null : () => fallback, timeout);

    [Fact]
    public async Task SpeaksWithTheChirpVoiceAndTheOriginalTurkish()
    {
        var google = FakeGoogle.Speaking();
        await using var synth = Make(google);
        var audio = await synth.SynthesizeLineAsync("Hadi  gidelim…", "[mutlu] hadi gidelim...", Voice);

        Assert.Equal(24000, audio.SampleRate);
        Assert.Equal(2400, audio.Samples.Length);
        var (request, body) = Assert.Single(google.Requests);
        Assert.Equal(GoogleTtsClient.SynthesizeUrl, request.RequestUri);
        Assert.Equal("test-key", Assert.Single(request.Headers.GetValues("x-goog-api-key")));
        Assert.DoesNotContain("test-key", request.RequestUri!.ToString());
        var json = JsonNode.Parse(body)!;
        Assert.Equal("Hadi gidelim...", json["input"]!["text"]!.GetValue<string>());
        Assert.Equal("tr-TR-Chirp3-HD-Orus", json["voice"]!["name"]!.GetValue<string>());
        Assert.Equal("tr-TR", json["voice"]!["languageCode"]!.GetValue<string>());
        Assert.Equal("LINEAR16", json["audioConfig"]!["audioEncoding"]!.GetValue<string>());
    }

    [Fact]
    public async Task SameLineIsTakenFromTheCacheNotFromGoogle()
    {
        var google = FakeGoogle.Speaking();
        await using (var synth = Make(google))
        {
            await synth.SynthesizeLineAsync("Bekle beni!", "bekle beni!", Voice);
            await synth.SynthesizeLineAsync("Bekle beni!", "bekle beni!", Voice);
        }
        Assert.Single(google.Requests);
        // Uygulama yeniden açılsa da (yeni motor) önbellek diskte.
        await using (var again = Make(google))
            await again.SynthesizeLineAsync("Bekle beni!", "bekle beni!", Voice);
        Assert.Single(google.Requests);
        // Başka ses ya da başka metin yeniden istenir.
        await using (var other = Make(google))
        {
            await other.SynthesizeLineAsync("Bekle beni!", "bekle beni!", new Uri("http://127.0.0.1:8787/voices/female_1.wav#Kore"));
            await other.SynthesizeLineAsync("Bekle!", "bekle!", Voice);
        }
        Assert.Equal(3, google.Requests.Count);
        Assert.Equal(3, Directory.EnumerateFiles(cache, "*.wav", SearchOption.AllDirectories).Count());
    }

    [Fact]
    public async Task GoogleErrorFallsBackToPocketWithANotice()
    {
        var google = new FakeGoogle((_, _) => Task.FromResult(FakeGoogle.Json(HttpStatusCode.Forbidden,
            """{"error":{"code":403,"message":"Cloud Text-to-Speech API has not been used in project 1 before or it is disabled.","status":"PERMISSION_DENIED"}}""")));
        var fallback = new FakeFallback();
        await using var synth = Make(google, fallback);
        var notices = new List<string>();
        synth.Notice += notices.Add;

        await synth.SynthesizeLineAsync("Eller yukarı!", "eller yukarı!", Voice);

        var (text, voice) = Assert.Single(fallback.Calls);
        Assert.Equal("eller yukarı!", text);
        // Chirp adı atılır: yedek motor aynı cinsiyetten Pocket sesini alır.
        Assert.Equal("http://127.0.0.1:8787/voices/male_2.wav", voice.AbsoluteUri);
        Assert.Contains("Text-to-Speech izni yok", Assert.Single(notices));
        Assert.Empty(Directory.Exists(cache) ? Directory.EnumerateFiles(cache, "*", SearchOption.AllDirectories) : []);
    }

    [Fact]
    public async Task SlowGoogleFallsBackAfterTheTimeout()
    {
        var google = new FakeGoogle(async (request, _) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(10));
            return FakeGoogle.Json(HttpStatusCode.OK, "{}");
        });
        var fallback = new FakeFallback();
        await using var synth = Make(google, fallback, TimeSpan.FromMilliseconds(150));
        string? notice = null;
        synth.Notice += message => notice = message;

        var started = DateTime.UtcNow;
        await synth.SynthesizeLineAsync("Hadi gidelim.", "hadi gidelim.", Voice);

        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5));
        Assert.Single(fallback.Calls);
        Assert.Contains("yanıt vermedi", notice);
    }

    [Fact]
    public async Task LocalEngineSkipsSlowLinesInsteadOfLoadingPocketToo()
    {
        var google = new FakeGoogle(async (_, _) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(1));
            return FakeGoogle.Json(HttpStatusCode.OK, new JsonObject { ["audioContent"] = Convert.ToBase64String(Wav()) }.ToJsonString());
        });
        var fallback = new FakeFallback();
        await using var synth = new CachedSpeechSynthesizer(new GoogleTtsClient(new HttpClient(google), () => "k"), cache, () => fallback,
            TimeSpan.FromMilliseconds(100), fallbackOnTimeout: false);
        await synth.StartAsync();
        await Assert.ThrowsAsync<LocalTtsException>(() => synth.SynthesizeLineAsync("Hadi.", "hadi.", Voice));
        Assert.Empty(fallback.Calls);
        Assert.Equal(0, fallback.Started);
        // Geç gelen ses yine önbelleğe yazılır: satır tekrar gelirse anında çalar.
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!Directory.Exists(cache) || !Directory.EnumerateFiles(cache, "*.wav", SearchOption.AllDirectories).Any())
        {
            Assert.True(DateTime.UtcNow < deadline);
            await Task.Delay(50);
        }
        await synth.SynthesizeLineAsync("Hadi.", "hadi.", Voice);
        Assert.Single(google.Requests);
    }

    [Fact]
    public async Task WithoutFallbackTheErrorIsReported()
    {
        var google = new FakeGoogle((_, _) => Task.FromResult(FakeGoogle.Json(HttpStatusCode.Unauthorized,
            """{"error":{"code":401,"message":"API keys are not supported by this API.","status":"UNAUTHENTICATED"}}""")));
        await using var synth = Make(google);
        var error = await Assert.ThrowsAsync<GoogleTtsException>(() => synth.SynthesizeLineAsync("Hadi.", "hadi.", Voice));
        Assert.Contains("AIza", error.Message);
    }

    [Fact]
    public async Task MissingKeyDoesNotCallGoogle()
    {
        var google = FakeGoogle.Speaking();
        var fallback = new FakeFallback();
        await using var synth = Make(google, fallback, key: "");
        await synth.SynthesizeLineAsync("Hadi.", "hadi.", Voice);
        Assert.Empty(google.Requests);
        Assert.Single(fallback.Calls);
    }

    [Fact]
    public async Task StartWarmsTheFallbackOnce()
    {
        var fallback = new FakeFallback();
        await using var synth = Make(FakeGoogle.Speaking(), fallback);
        await synth.StartAsync();
        await synth.StartAsync();
        await Task.Delay(50);
        Assert.Equal(1, fallback.Started);
    }

    [Fact]
    public async Task KeyTestCountsTurkishChirpVoices()
    {
        var google = new FakeGoogle((_, _) => Task.FromResult(FakeGoogle.Json(HttpStatusCode.OK,
            """{"voices":[{"name":"tr-TR-Chirp3-HD-Orus"},{"name":"tr-TR-Chirp3-HD-Kore"},{"name":"tr-TR-Wavenet-A"}]}""")));
        var result = await GoogleTtsClient.TestAsync(new HttpClient(google), " key ");
        Assert.Equal(GoogleTtsState.Valid, result.State);
        Assert.Equal(2, result.ChirpVoices);
        var (request, _) = Assert.Single(google.Requests);
        Assert.Equal("key", Assert.Single(request.Headers.GetValues("x-goog-api-key")));
    }

    [Fact]
    public void HeaderlessAudioGetsAWavHeader()
    {
        var wav = GoogleTtsClient.EnsureWav(new byte[100], 24000);
        Assert.Equal(144, wav.Length);
        var audio = SpeechAudio.FromWav(wav);
        Assert.Equal(50, audio.Samples.Length);
        Assert.Same(wav, GoogleTtsClient.EnsureWav(wav, 24000));
    }

    [Fact]
    public void CacheTrimDeletesLeastRecentlyPlayedLinesFirst()
    {
        var directory = Path.Combine(Path.GetTempPath(), "vicedub-cache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(directory, "ab"));
        try
        {
            var now = DateTime.UtcNow;
            for (var i = 0; i < 10; i++)
            {
                var path = Path.Combine(directory, "ab", $"{i}.wav");
                File.WriteAllBytes(path, new byte[1000]);
                File.SetLastWriteTimeUtc(path, now.AddMinutes(i));
            }
            CachedSpeechSynthesizer.TrimCache(directory, 20_000);
            Assert.Equal(10, Directory.GetFiles(directory, "*.wav", SearchOption.AllDirectories).Length);

            // 10 kB, sınır 8 kB: dörtte üçüne (6 kB) inene dek en eskiler gider.
            CachedSpeechSynthesizer.TrimCache(directory, 8_000);
            var left = Directory.GetFiles(directory, "*.wav", SearchOption.AllDirectories).Select(Path.GetFileNameWithoutExtension).Order().ToArray();
            Assert.Equal(["4", "5", "6", "7", "8", "9"], left);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
}

public class GoogleDubberTests
{
    private sealed class LineSynth : ISpeechSynthesizer, ILineSynthesizer, IDubbingNotices
    {
        public List<(string Turkish, string Prepared, Uri Voice)> Calls { get; } = [];
        public event Action<string>? Notice;
        public void Warn(string message) => Notice?.Invoke(message);
        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<SpeechAudio> SynthesizeAsync(string text, Uri voice, CancellationToken cancellationToken = default) =>
            SynthesizeLineAsync(text, text, voice, cancellationToken);
        public Task<SpeechAudio> SynthesizeLineAsync(string turkish, string prepared, Uri voice, CancellationToken cancellationToken = default)
        {
            lock (Calls) Calls.Add((turkish, prepared, voice));
            return Task.FromResult(new SpeechAudio([.. Enumerable.Range(0, 1200).Select(i => MathF.Sin(i * 0.1f) * 0.5f)], 24000));
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class Model(LineSynth synth) : IDubbingModel
    {
        public bool IsInstalled => true;
        public long DownloadBytes => 0;
        public Task DownloadAsync(IProgress<double> progress, CancellationToken cancellationToken) => Task.CompletedTask;
        public byte[] VoiceFile(DubbingVoice voice) => [];
        public ISpeechSynthesizer CreateSynthesizer() => synth;
    }

    private sealed class Audio : IAudioOutput
    {
        public int Played;
        public void Play(byte[] wav) => Interlocked.Increment(ref Played);
        public void Stop() { }
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Koşul zamanında sağlanmadı");
            await Task.Delay(20);
        }
    }

    /// Örnek sahne: Jason, Lucia ve polis üç ayrı Chirp sesiyle; polise kalıcı ses ayrılır.
    [Fact]
    public async Task EachCharacterSpeaksWithItsOwnChirpVoice()
    {
        var synth = new LineSynth();
        var audio = new Audio();
        using var server = new SubtitleServer(0);
        INamedVoiceCast? saved = null;
        var dubber = new Dubber(new Model(synth), audio, () => server, () => 8787, action => action())
        {
            Output = DubbingOutput.Computer,
            NamedCast = new ChirpCast(),
        };
        dubber.NamedCastChanged += cast => saved = cast;
        dubber.Speak([
            new SpokenLine("Let's go.", "Hadi gidelim.", "Jason"),
            new SpokenLine("Wait for me!", "Bekle beni!", "Lucia"),
            new SpokenLine("Hands up!", "Eller yukarı!", "Police"),
        ]);
        await WaitUntil(() => audio.Played == 3);

        Assert.Equal("Hadi gidelim.", synth.Calls[0].Turkish);
        Assert.Equal("hadi gidelim.", synth.Calls[0].Prepared);
        var voices = synth.Calls.Select(call => call.Voice.Fragment.TrimStart('#')).ToList();
        Assert.Equal(["Orus", "Kore"], voices.Take(2));
        Assert.Equal(3, voices.Distinct().Count());
        Assert.StartsWith("http://127.0.0.1:8787/voices/male_", synth.Calls[0].Voice.AbsoluteUri);
        Assert.StartsWith("http://127.0.0.1:8787/voices/female_", synth.Calls[1].Voice.AbsoluteUri);
        Assert.NotNull(saved);
        Assert.Equal(voices[2], saved!.AssignedVoices["POLICE"]);
        await dubber.DisposeAsync();
    }

    [Fact]
    public async Task SoundDescriptionsAreSkippedAndNamesSpokenTheTurkishWay()
    {
        var synth = new LineSynth();
        var audio = new Audio();
        using var server = new SubtitleServer(0);
        var dubber = new Dubber(new Model(synth), audio, () => server, () => 8787, action => action())
        {
            Output = DubbingOutput.Computer,
            NamedCast = new OmniCast(),
        };
        dubber.Speak([new SpokenLine("[both laugh]", "[ikisi de güler]"), new SpokenLine("Lucia, wait!", "Lucia, bekle! [güler]", "Jason")]);
        await WaitUntil(() => synth.Calls.Count == 2);
        Assert.Equal("[laughter]", synth.Calls[0].Turkish);
        Assert.Equal("Lusiya, bekle! [laughter]", synth.Calls[1].Turkish);
        Assert.Equal("jason", synth.Calls[1].Voice.Fragment.TrimStart('#'));
        await dubber.DisposeAsync();
    }

    private sealed class SlowLineSynth : ISpeechSynthesizer, ILineSynthesizer
    {
        public int Canceled;
        public List<string> Done { get; } = [];
        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<SpeechAudio> SynthesizeAsync(string text, Uri voice, CancellationToken cancellationToken = default) =>
            SynthesizeLineAsync(text, text, voice, cancellationToken);
        public async Task<SpeechAudio> SynthesizeLineAsync(string turkish, string prepared, Uri voice, CancellationToken cancellationToken = default)
        {
            try { await Task.Delay(turkish.StartsWith("Eski") ? 600 : 10, cancellationToken); }
            catch (OperationCanceledException) { Interlocked.Increment(ref Canceled); throw; }
            lock (Done) Done.Add(turkish);
            return new SpeechAudio(new float[1200], 24000);
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class SlowModel(SlowLineSynth synth) : IDubbingModel
    {
        public bool IsInstalled => true;
        public long DownloadBytes => 0;
        public Task DownloadAsync(IProgress<double> progress, CancellationToken cancellationToken) => Task.CompletedTask;
        public byte[] VoiceFile(DubbingVoice voice) => [];
        public ISpeechSynthesizer CreateSynthesizer() => synth;
    }

    /// Motor yavaş kalıp sıra birikince çok geride kalan cümle atlanır (arkasında daha yenisi varsa); en yenisi söylenir.
    [Fact]
    public async Task LateLinesAreSkippedWhenNewerOnesWait()
    {
        var synth = new SlowLineSynth();
        var audio = new Audio();
        using var server = new SubtitleServer(0);
        var errors = new List<string>();
        var dubber = new Dubber(new SlowModel(synth), audio, () => server, () => 8787, action => action())
        {
            Output = DubbingOutput.Computer,
            NamedCast = new OmniCast(),
            MaxLag = TimeSpan.FromMilliseconds(150),
        };
        dubber.Failed += errors.Add;
        dubber.Speak([new SpokenLine("Old.", "Eski cümle.", "Jason")]);
        await Task.Delay(50);
        dubber.Speak([new SpokenLine("Middle.", "Orta cümle.", "Lucia")]);
        dubber.Speak([new SpokenLine("New.", "Yeni cümle.", "Lucia")]);
        await WaitUntil(() => audio.Played == 2);
        lock (synth.Done) Assert.Equal(["Eski cümle.", "Yeni cümle."], synth.Done);
        Assert.Equal(0, Volatile.Read(ref synth.Canceled));
        Assert.Empty(errors);
        await dubber.DisposeAsync();
    }

    [Fact]
    public async Task OnlyNamedSpeakersSkipsScreenHintsWithoutInterrupting()
    {
        var synth = new LineSynth();
        var audio = new Audio();
        using var server = new SubtitleServer(0);
        var dubber = new Dubber(new Model(synth), audio, () => server, () => 8787, action => action())
        {
            Output = DubbingOutput.Computer,
            NamedCast = new OmniCast(),
            OnlyNamedSpeakers = true,
        };
        dubber.Speak([new SpokenLine("Take your shot.", "Atışını yap.")]);
        dubber.Speak([new SpokenLine("Let's go.", "Hadi gidelim.", "Jason")]);
        dubber.Speak([new SpokenLine("Enter the Rusty Anchor", "Rusty Anchor'a gir")]);
        await WaitUntil(() => audio.Played == 1);
        await Task.Delay(150);
        Assert.Equal(["Hadi gidelim."], synth.Calls.Select(call => call.Turkish));
        await dubber.DisposeAsync();
    }

    [Fact]
    public async Task ChirpPreviewUsesTheChosenVoiceAndNoticesReachTheApp()
    {
        var synth = new LineSynth();
        var audio = new Audio();
        using var server = new SubtitleServer(0);
        var errors = new List<string>();
        var dubber = new Dubber(new Model(synth), audio, () => server, () => 8787, action => action()) { NamedCast = new ChirpCast() };
        dubber.Failed += errors.Add;
        dubber.Preview("Leda");
        await WaitUntil(() => audio.Played == 1);
        Assert.Equal("Leda", synth.Calls[0].Voice.Fragment.TrimStart('#'));
        synth.Warn("Google: yanıt vermedi");
        Assert.Equal(["Google: yanıt vermedi"], errors);
        await dubber.DisposeAsync();
    }
}
