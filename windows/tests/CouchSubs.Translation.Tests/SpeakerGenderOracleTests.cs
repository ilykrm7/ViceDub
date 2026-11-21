// SPDX-License-Identifier: AGPL-3.0-only

using CouchSubs.Core.Dubbing;

namespace CouchSubs.Translation.Tests;

public class SpeakerGenderOracleTests
{
    [Theory]
    [InlineData("""{"candidates":[{"content":{"parts":[{"text":"female"}]}}]}""", VoiceGender.Female)]
    [InlineData("""{"candidates":[{"content":{"parts":[{"text":"Male."}]}}]}""", VoiceGender.Male)]
    [InlineData("""{"candidates":[{"content":{"parts":[{"text":"thinking about male cops","thought":true},{"text":"female"}]}}]}""", VoiceGender.Female)]
    [InlineData("""{"candidates":[{"content":{"parts":[{"text":"unknown"}]}}]}""", null)]
    [InlineData("""{"error":{"code":429}}""", null)]
    public void ReadsTheOneWordAnswer(string json, VoiceGender? expected) => Assert.Equal(expected, SpeakerGenderOracle.Parse(json));

    [Fact]
    public async Task UsedUpQuotaIsReportedNotTakenAsUnknown()
    {
        using var http = new HttpClient(new FixedResponse(System.Net.HttpStatusCode.TooManyRequests));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SpeakerGenderOracle("anahtar", http: http).AskAsync("Vicki", "GTA 6", ["Vicki: Hey."]));
        Assert.Contains("429", error.Message);
    }

    private sealed class FixedResponse(System.Net.HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent("""{"error":{"code":429}}""") });
    }

    [Fact]
    public async Task RequestCarriesTheNameGameAndLines()
    {
        using var request = new SpeakerGenderOracle("anahtar").Build("Andy", "GTA 6", ["Andy: Are you okay?", "Andy, listen."]);
        Assert.Contains("gemini-3.6-flash", request.RequestUri!.AbsoluteUri);
        Assert.Equal("anahtar", request.Headers.GetValues("x-goog-api-key").Single());
        var body = await request.Content!.ReadAsStringAsync();
        Assert.Contains("Andy", body);
        Assert.Contains("GTA 6", body);
        Assert.Contains("Are you okay?", body);
    }
}
