// SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json;
using CouchSubs.Core.Dubbing;
using Xunit;

namespace CouchSubs.Core.Tests;

public class ChirpCastTests
{
    [Fact]
    public void CatalogHasThirtyDistinctVoicesOfBothGenders()
    {
        Assert.Equal(30, ChirpVoices.All.Count);
        Assert.Equal(30, ChirpVoices.All.Select(voice => voice.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(14, ChirpVoices.All.Count(voice => voice.Gender == VoiceGender.Female));
        Assert.Equal("tr-TR-Chirp3-HD-Orus", ChirpVoices.FullName("Orus"));
        Assert.Equal("tr-TR-Chirp3-HD-Orus", ChirpVoices.FullName("tr-TR-Chirp3-HD-Orus"));
        Assert.Equal("Orus (erkek, sert)", ChirpVoices.Find("orus")!.Label);
    }

    [Fact]
    public void MainCharactersHaveTheirOwnVoicesFromTheStart()
    {
        var cast = new ChirpCast();
        var jason = cast.VoiceFor(new SpokenLine("Let's go.", "Hadi gidelim.", "Jason"), out var jasonAssigned);
        var lucia = cast.VoiceFor(new SpokenLine("Wait for me!", "Bekle beni!", "LUCIA"), out var luciaAssigned);
        Assert.False(jasonAssigned);
        Assert.False(luciaAssigned);
        Assert.Equal(VoiceGender.Male, ChirpVoices.Find(jason)!.Gender);
        Assert.Equal(VoiceGender.Female, ChirpVoices.Find(lucia)!.Gender);
        Assert.NotEqual(jason, lucia);
    }

    [Fact]
    public void NewSpeakerGetsAnUnusedVoiceAndKeepsIt()
    {
        var cast = new ChirpCast();
        var police = cast.VoiceFor(new SpokenLine("Hands up!", "Eller yukarı!", "Police"), out var assigned);
        Assert.True(assigned);
        Assert.DoesNotContain(police, new[] { cast.Narrator, cast.Partner, cast.Assignments["JASON"], cast.Assignments["LUCIA"] });
        Assert.Equal(VoiceGender.Male, ChirpVoices.Find(police)!.Gender);
        Assert.Equal(police, cast.VoiceFor(new SpokenLine("Freeze!", "Kıpırdama!", "POLICE"), out var again));
        Assert.False(again);
        Assert.Equal(police, cast.Assignments["POLICE"]);
    }

    [Fact]
    public void GenderIsGuessedFromTheName()
    {
        var cast = new ChirpCast();
        var cal = cast.VoiceFor(new SpokenLine("", "", "Cal"), out _);
        var roxy = cast.VoiceFor(new SpokenLine("", "", "Roxy"), out _);
        var guard = cast.VoiceFor(new SpokenLine("", "", "Security Guard"), out _);
        Assert.Equal(VoiceGender.Male, ChirpVoices.Find(cal)!.Gender);
        Assert.Equal(VoiceGender.Female, ChirpVoices.Find(roxy)!.Gender);
        Assert.Equal(VoiceGender.Male, ChirpVoices.Find(guard)!.Gender);
        Assert.Equal(VoiceGender.Male, NameGender.Guess("JASON"));
        Assert.Equal(VoiceGender.Female, NameGender.Guess("Lucia"));
    }

    [Fact]
    public void ManyCharactersSpreadOverAllVoicesOfTheirGender()
    {
        var cast = new ChirpCast();
        var voices = Enumerable.Range(1, 14).Select(i => cast.VoiceFor(new SpokenLine("", "", $"Man {i}"), out _)).ToList();
        // 16 erkek sesinden Jason, anlatıcı ve iki karakter dışındakiler önce kullanılır: ilk 14 kişide tekrar yok.
        Assert.Equal(14, voices.Distinct().Count());
        Assert.All(voices, voice => Assert.Equal(VoiceGender.Male, ChirpVoices.Find(voice)!.Gender));
    }

    [Fact]
    public void UnlabeledLinesUseNarratorAndDialogueAlternates()
    {
        var cast = new ChirpCast { Narrator = "Charon", Partner = "Leda" };
        Assert.Equal("Charon", cast.VoiceFor(new SpokenLine("", "Bir zamanlar..."), out _));
        Assert.Equal("Leda", cast.VoiceFor(new SpokenLine("", "Kim o?", NewTurn: true), out _));
        Assert.Equal("Charon", cast.VoiceFor(new SpokenLine("", "Benim.", NewTurn: true), out _));
    }

    [Fact]
    public void UnknownSavedVoiceIsReplaced()
    {
        var cast = new ChirpCast();
        cast.Assign("NoSuchVoice", "Cal");
        var voice = cast.VoiceFor(new SpokenLine("", "", "Cal"), out var assigned);
        Assert.True(assigned);
        Assert.NotNull(ChirpVoices.Find(voice));
    }

    [Fact]
    public void FallbackVoiceKeepsTheGenderAndIsStable()
    {
        foreach (var voice in ChirpVoices.All)
        {
            var fallback = ChirpVoices.Fallback(voice.Name);
            Assert.Equal(voice.Gender, fallback.Gender());
            Assert.Equal(fallback, ChirpVoices.Fallback(voice.Name));
        }
    }

    [Fact]
    public void CastSurvivesSettingsRoundTrip()
    {
        var cast = new ChirpCast { Narrator = "Charon" };
        cast.Assign("Fenrir", "Cal");
        var json = JsonSerializer.Serialize(cast);
        var back = JsonSerializer.Deserialize<ChirpCast>(json)!;
        Assert.Equal("Charon", back.Narrator);
        Assert.Equal("Fenrir", back.Assignments["CAL"]);
        Assert.Equal("Orus", back.Assignments["JASON"]);
        // Eski ayar dosyasında Google bölümü yoksa ana karakterler hazır gelir.
        var empty = JsonSerializer.Deserialize<ChirpCast>("{}")!;
        Assert.Equal("Kore", empty.Assignments["LUCIA"]);
    }
}
