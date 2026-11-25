// SPDX-License-Identifier: AGPL-3.0-only

using CouchSubs.Core;
using CouchSubs.Core.Dubbing;
using Xunit;

namespace CouchSubs.Shell.Tests;

public class DubberTests
{
    private sealed class FakeSynth : ISpeechSynthesizer
    {
        public List<(string Text, Uri Voice)> Calls { get; } = [];
        public TimeSpan Delay { get; init; }
        /// <summary>Verilirse her seslendirme bu açılana kadar bekler: testler süreye değil sıraya dayanır.</summary>
        public TaskCompletionSource? Gate { get; set; }
        /// <summary>Üretilen sesin örnek sayısı (24 kHz).</summary>
        public int Length { get; init; } = 1200;
        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public async Task<SpeechAudio> SynthesizeAsync(string text, Uri voice, CancellationToken cancellationToken = default)
        {
            lock (Calls) Calls.Add((text, voice));
            if (Gate is { } gate) await gate.Task;
            if (Delay > TimeSpan.Zero) await Task.Delay(Delay, cancellationToken);
            // 0,05 sn ses: testler hızlı biter.
            return new SpeechAudio([.. Enumerable.Range(0, Length).Select(i => MathF.Sin(i * 0.1f) * 0.5f)], 24000);
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeModel(FakeSynth synth) : IDubbingModel
    {
        public bool IsInstalled => true;
        public long DownloadBytes => 0;
        public Task DownloadAsync(IProgress<double> progress, CancellationToken cancellationToken) => Task.CompletedTask;
        public byte[] VoiceFile(DubbingVoice voice) => [1, 2, 3];
        public ISpeechSynthesizer CreateSynthesizer() => synth;
    }

    private sealed class FakeAudio : IAudioOutput
    {
        public int Played;
        public int Stopped;
        public List<int> Lengths { get; } = [];
        public void Play(byte[] wav)
        {
            lock (Lengths) Lengths.Add(wav.Length);
            Interlocked.Increment(ref Played);
        }
        public void Stop() => Interlocked.Increment(ref Stopped);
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

    [Fact]
    public async Task LinesAreVoicedInOrderWithEmotionAndTheCharactersVoice()
    {
        var synth = new FakeSynth();
        var audio = new FakeAudio();
        using var server = new SubtitleServer(0);
        VoiceCast? saved = null;
        var dubber = new Dubber(new FakeModel(synth), audio, () => server, () => 8787, action => action())
        {
            Output = DubbingOutput.Computer,
        };
        dubber.CastChanged += cast => saved = cast;
        dubber.Speak([new SpokenLine("Get back!", "Geri çekil!", "KRATOS"), new SpokenLine("Okay.", "Tamam.", "Freya")]);
        await WaitUntil(() => audio.Played == 2);

        Assert.Equal("[kızgın] geri çekil!", synth.Calls[0].Text);
        Assert.Equal("tamam.", synth.Calls[1].Text);
        Assert.StartsWith("http://127.0.0.1:8787/voices/male_", synth.Calls[0].Voice.AbsoluteUri);
        Assert.StartsWith("http://127.0.0.1:8787/voices/female_", synth.Calls[1].Voice.AbsoluteUri);
        Assert.NotNull(saved);
        Assert.Equal(2, saved!.Assignments.Count);
        await dubber.DisposeAsync();
    }

    [Fact]
    public async Task OldLinesAreDroppedWhenSpeechFallsBehind()
    {
        var synth = new FakeSynth();
        var audio = new FakeAudio();
        using var server = new SubtitleServer(0);
        var dubber = new Dubber(new FakeModel(synth), audio, () => server, () => 8787, action => action()) { Output = DubbingOutput.Computer };
        dubber.Speak([.. Enumerable.Range(1, Dubber.Backlog + 3).Select(i => new SpokenLine($"Line {i}.", $"Satır {i}."))]);
        await WaitUntil(() => audio.Played == Dubber.Backlog);
        await Task.Delay(200);
        Assert.Equal(Dubber.Backlog, audio.Played);
        Assert.Equal("satır dört.", synth.Calls[0].Text);
        await dubber.DisposeAsync();
    }

    /// <summary>Altyazı kalkıp geri gelince ya da yeniden okununca aynı cümle ikinci kez seslendirilmez.</summary>
    [Fact]
    public async Task SameLineFromTheSameSpeakerIsNotSpokenAgainRightAway()
    {
        var synth = new FakeSynth();
        var audio = new FakeAudio();
        using var server = new SubtitleServer(0);
        var dubber = new Dubber(new FakeModel(synth), audio, () => server, () => 8787, action => action()) { Output = DubbingOutput.Computer };
        dubber.Speak([new SpokenLine("Focus.", "Odaklan.", "Lucia")]);
        await WaitUntil(() => audio.Played == 1);
        // Büyük/küçük harf ve noktalama farkı aynı cümle sayılır; başka konuşanın aynı sözü okunur.
        dubber.Speak([new SpokenLine("Focus!", "odaklan!", "LUCIA"), new SpokenLine("Focus.", "Odaklan.", "Jason")]);
        await WaitUntil(() => audio.Played == 2);
        await Task.Delay(200);
        Assert.Equal(2, audio.Played);
        // Süre dolunca yeniden okunur.
        dubber.RepeatWindow = TimeSpan.Zero;
        dubber.Speak([new SpokenLine("Focus.", "Odaklan.", "Lucia")]);
        await WaitUntil(() => audio.Played == 3);
        await dubber.DisposeAsync();
    }

    /// Yeni altyazı gelince önceki altyazının bekleyen cümleleri atılmaz; yenisi onların arkasına girer.
    [Fact]
    public async Task NewSubtitleQueuesBehindPendingLines()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var synth = new FakeSynth { Gate = gate };
        var audio = new FakeAudio();
        using var server = new SubtitleServer(0);
        var dubber = new Dubber(new FakeModel(synth), audio, () => server, () => 8787, action => action()) { Output = DubbingOutput.Computer };
        dubber.Speak([new SpokenLine("One.", "Bir."), new SpokenLine("Two.", "İki."), new SpokenLine("Three.", "Üç.")]);
        await WaitUntil(() => { lock (synth.Calls) return synth.Calls.Count == 1; });
        dubber.Speak([new SpokenLine("Next.", "Sonraki.")]);
        gate.SetResult();
        await WaitUntil(() => audio.Played == 4);
        lock (synth.Calls) Assert.Equal(["bir.", "iki.", "üç.", "sonraki."], synth.Calls.Select(call => call.Text));
        await dubber.DisposeAsync();
    }

    /// <summary>Konuşma yarıda kalmaz: yeni altyazı gelince çalan cümle kesilmez, yenisi ondan sonra çalınır.</summary>
    [Fact]
    public async Task NewSubtitleDoesNotCutTheLineStillPlaying()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var synth = new FakeSynth { Gate = gate };
        var audio = new FakeAudio();
        using var server = new SubtitleServer(0);
        var dubber = new Dubber(new FakeModel(synth), audio, () => server, () => 8787, action => action()) { Output = DubbingOutput.Computer };
        dubber.Speak([new SpokenLine("One.", "Bir.")]);
        await WaitUntil(() => { lock (synth.Calls) return synth.Calls.Count == 1; });
        dubber.Speak([new SpokenLine("Next.", "Sonraki.")]);
        Assert.Equal(0, audio.Stopped);
        gate.SetResult();
        await WaitUntil(() => audio.Played == 2);
        Assert.Equal(0, audio.Stopped);
        lock (synth.Calls) Assert.Equal(["bir.", "sonraki."], synth.Calls.Select(call => call.Text));
        await dubber.DisposeAsync();
    }

    /// Arkasında cümle bekleyen cümle hızlı çalınır (sıra erir); sonuncusu normal hızda.
    [Fact]
    public async Task QueuedLinesPlayFasterUntilTheQueueIsEmpty()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var synth = new FakeSynth { Gate = gate, Length = 9600 };
        var audio = new FakeAudio();
        using var server = new SubtitleServer(0);
        var dubber = new Dubber(new FakeModel(synth), audio, () => server, () => 8787, action => action()) { Output = DubbingOutput.Computer };
        dubber.Speak([new SpokenLine("One.", "Bir."), new SpokenLine("Two.", "İki."), new SpokenLine("Three.", "Üç.")]);
        gate.SetResult();
        await WaitUntil(() => audio.Played == 3);
        lock (audio.Lengths) Assert.True(audio.Lengths[0] < audio.Lengths[2], string.Join(", ", audio.Lengths));
        await dubber.DisposeAsync();
    }

    [Theory]
    [InlineData(0, 0.5, 1.0)]
    [InlineData(1, 0.5, 1.12)]
    [InlineData(0, 3.0, 1.12)]
    [InlineData(2, 0.5, 1.25)]
    [InlineData(0, 5.0, 1.25)]
    public void TempoGrowsWithTheQueueAndTheDelay(int behind, double lateSeconds, double rate) =>
        Assert.Equal(rate, Dubber.Tempo(behind, TimeSpan.FromSeconds(lateSeconds)));

    [Fact]
    public void BusyQueueLowersStepsAndUsesNativeSpeed()
    {
        var calm = SpeechPace.ForQueue(16, 8, behind: 0, TimeSpan.Zero, catchUpWithSpeed: true);
        Assert.Equal(new SpeechPace(16, 1), calm);
        var busy = SpeechPace.ForQueue(16, 10, behind: 2, TimeSpan.FromSeconds(1), catchUpWithSpeed: true);
        Assert.Equal(new SpeechPace(10, 1.25), busy);
        var stretch = SpeechPace.ForQueue(16, 8, behind: 2, TimeSpan.FromSeconds(1), catchUpWithSpeed: false);
        Assert.Equal(new SpeechPace(8, 1), stretch);
    }

    [Fact]
    public async Task PreviewAlwaysPlaysOnTheComputer()
    {
        var synth = new FakeSynth();
        var audio = new FakeAudio();
        using var server = new SubtitleServer(0);
        var dubber = new Dubber(new FakeModel(synth), audio, () => server, () => 8787, action => action()) { Output = DubbingOutput.Tv };
        dubber.Preview(DubbingVoice.Female2);
        await WaitUntil(() => audio.Played == 1);
        Assert.EndsWith("/voices/female_2.wav", synth.Calls[0].Voice.AbsoluteUri);
        await dubber.DisposeAsync();
    }
}

public class AppVersionTests
{
    [Theory]
    [InlineData("0.1.0-beta.10", "0.1.0-beta.9", true)]
    [InlineData("0.1.0", "0.1.0-beta.12", true)]
    [InlineData("0.2.0-beta.1", "0.1.0", true)]
    [InlineData("v0.1.0-beta.9", "0.1.0-beta.9", false)]
    [InlineData("0.1.0-beta.9", "0.1.0-beta.10", false)]
    [InlineData("0.1.0-beta.9", "0.1.0", false)]
    public void PreReleaseNumbersCompareAsNumbers(string candidate, string current, bool newer) =>
        Assert.Equal(newer, AppVersion.IsNewer(candidate, current));
}
