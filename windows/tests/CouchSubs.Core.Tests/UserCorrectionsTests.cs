// SPDX-License-Identifier: AGPL-3.0-only

using CouchSubs.Core.Dubbing;

namespace CouchSubs.Core.Tests;

public class UserCorrectionsTests
{
    [Fact]
    public void CorrectionMatchesTheSameLineReadSlightlyDifferently()
    {
        var corrections = new UserCorrections();
        corrections.Set("You find 'em, I'll take 'em, baby.", "Sen bul, ben yutarım bebeğim.");
        Assert.True(corrections.TryGet("you find ’em, I'll take ’em baby", out var translation));
        Assert.Equal("Sen bul, ben yutarım bebeğim.", translation);
        Assert.False(corrections.TryGet("You find them.", out _));
    }

    [Fact]
    public void CorrectionsSurviveARestartAndEmptyRemovesThem()
    {
        var file = Path.Combine(Path.GetTempPath(), "vicedub-duzeltme-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            new UserCorrections(file).Set("Hey.", "Selam.");
            var reloaded = new UserCorrections(file);
            Assert.True(reloaded.TryGet("Hey.", out var translation));
            Assert.Equal("Selam.", translation);
            reloaded.Set("Hey.", "");
            Assert.False(new UserCorrections(file).TryGet("Hey.", out _));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task CorrectedLineSkipsTheEngineAndIsVoicedAsWritten()
    {
        var corrections = new UserCorrections();
        corrections.Set("I'll ask around.", "Etrafa sorarım.");
        var engine = new CountingTranslator();
        var translator = new CorrectedTranslator(engine, corrections);
        Assert.Equal("Etrafa sorarım.", await translator.TranslateAsync("I'll ask around."));
        Assert.Equal(0, engine.Calls);
        Assert.Equal([new SpokenLine("I'll ask around.", "Etrafa sorarım.")], translator.SpokenLines("I'll ask around."));
        Assert.Equal("motor: Okay.", await translator.TranslateAsync("Okay."));
        Assert.Equal(1, engine.Calls);
    }

    private sealed class CountingTranslator : ITextTranslator
    {
        public int Calls { get; private set; }

        public Task<string> TranslateAsync(string text, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult("motor: " + text);
        }
    }
}
