// SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json;
using CouchSubs.Core.Dubbing;
using Xunit;

namespace CouchSubs.Core.Tests;

public class OmniCastTests
{
    [Fact]
    public void CatalogVoicesAreDistinctAndFullyDesigned()
    {
        Assert.Equal(OmniVoices.All.Count, OmniVoices.All.Select(voice => voice.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        // Aynı tarif ve tohum, farklı örnek cümleyle başka bir sestir (Lucia ile Kadın 1 gibi).
        Assert.Equal(OmniVoices.All.Count, OmniVoices.All.Select(voice => (voice.Instruct, voice.Seed, voice.Reference)).Distinct().Count());
        Assert.All(OmniVoices.All, voice =>
        {
            Assert.False(string.IsNullOrWhiteSpace(voice.Instruct));
            Assert.StartsWith(voice.Gender == VoiceGender.Female ? "female" : "male", voice.Instruct);
        });
        Assert.Equal("Erkek 1 (erkek, orta yaş, kalın)", OmniVoices.Find("erkek-derin")!.Label);
    }

    [Fact]
    public void MainCharactersAndNewSpeakersGetFittingVoices()
    {
        var cast = new OmniCast();
        Assert.Equal("jason", cast.VoiceFor(new SpokenLine("", "", "Jason"), out var jasonAssigned));
        Assert.Equal("lucia", cast.VoiceFor(new SpokenLine("", "", "LUCIA"), out _));
        Assert.False(jasonAssigned);
        var donnie = cast.VoiceFor(new SpokenLine("", "", "Donnie"), out var assigned);
        Assert.True(assigned);
        Assert.Equal(VoiceGender.Male, cast.Find(donnie)!.Gender);
        Assert.DoesNotContain(donnie, new[] { "jason", "cal", cast.Narrator });
        Assert.Equal(donnie, cast.VoiceFor(new SpokenLine("", "", "DONNIE"), out _));
        Assert.Equal("cal", cast.VoiceFor(new SpokenLine("", "", "Cal"), out _));
        Assert.StartsWith("female", cast.FallbackFor("kadin-genc").FileName());
        Assert.StartsWith("male", cast.FallbackFor("erkek-derin").FileName());
    }

    /// Ana karaktere özel ses (Cal) yeni karakterlere dağıtılmaz, kaç karakter gelirse gelsin.
    [Fact]
    public void ReservedVoicesAreNeverGivenToNewCharacters()
    {
        var cast = new OmniCast();
        var given = Enumerable.Range(1, 40).Select(i => cast.VoiceFor(new SpokenLine("", "", $"Thug {i}"), out _)).ToList();
        Assert.DoesNotContain(given, voice => voice is "jason" or "lucia" or "cal");
        Assert.Contains(OmniVoices.All, voice => voice.Reserved && voice.Reference is not null);
    }

    [Fact]
    public void CastSurvivesSettingsRoundTripAndCopies()
    {
        var cast = new OmniCast();
        cast.Assign("erkek-sert", "Cal");
        var back = JsonSerializer.Deserialize<OmniCast>(JsonSerializer.Serialize(cast))!;
        Assert.Equal("erkek-sert", back.Assignments["CAL"]);
        Assert.Equal("erkek-olgun", back.Narrator);
        INamedVoiceCast copy = back.CopyCast();
        Assert.IsType<OmniCast>(copy);
        copy.Assign("erkek-yasli", "Cal");
        Assert.Equal("erkek-sert", back.Assignments["CAL"]);
    }
}

public class SpeechNamesTests
{
    [Theory]
    [InlineData("İşte burada. Lucia, bu Cal.", "İşte burada. Lusiya, bu Kal.")]
    [InlineData("Lucia'nın arabası nerede?", "Lusiya'nın arabası nerede?")]
    [InlineData("JASON! Bekle!", "Ceysın! Bekle!")]
    [InlineData("Donnie o yeyoları satmak üzere.", "Doni o yeyoları satmak üzere.")]
    [InlineData("California'ya gidiyoruz, Calvin de geliyor.", "California'ya gidiyoruz, Calvin de geliyor.")]
    [InlineData("Brian's Marina'da J-Dog ile.", "Brayın's Marina'da Cey Dog ile.")]
    [InlineData("FIB peşimizde, Dr. Smith çağırdı.", "ef ay bi peşimizde, Doktor Smith çağırdı.")]
    [InlineData("Mr. Cal, LSPD burada.", "Bay Kal, el es pe de burada.")]
    [InlineData("Mrs. Lucia geldi.", "Bayan Lusiya geldi.")]
    public void EnglishNamesAreSpokenTheTurkishWay(string text, string spoken) => Assert.Equal(spoken, SpeechNames.Respell(text));
}

public class SoundTagTests
{
    [Theory]
    [InlineData("[ikisi de güler]", "")]
    [InlineData("Lucia: Mmm... [güler] Bayat bira kokusu.", "Lucia: Mmm... Bayat bira kokusu.")]
    [InlineData("*iç çeker* Tamam, gidelim.", "Tamam, gidelim.")]
    [InlineData("♪ müzik çalıyor ♪", "")]
    [InlineData("Ona (yani Cal'e) söyle.", "Ona (yani Cal'e) söyle.")]
    [InlineData("Peki (güler) neden?", "Peki neden?")]
    public void SoundDescriptionsAreNotSpoken(string text, string spoken) => Assert.Equal(spoken, SpeechNames.WithoutSoundTags(text));

    [Theory]
    [InlineData("[güler]", "[laughter]")]
    [InlineData("Tamam. [iç çeker] Gidelim.", "Tamam. [sigh] Gidelim.")]
    [InlineData("*öksürür* Dur.", "[cough] Dur.")]
    [InlineData("♪ müzik ♪ Devam.", "Devam.")]
    public void OmniVoiceKeepsKnownSoundTags(string text, string spoken) => Assert.Equal(spoken, SpeechNames.ForOmniVoice(text));
}

public class NameGenderLikelyTests
{
    [Theory]
    [InlineData("Méndez", VoiceGender.Male)]
    [InlineData("GALECKI", VoiceGender.Male)]
    [InlineData("Mattia", VoiceGender.Male)]
    [InlineData("Kat", VoiceGender.Female)]
    [InlineData("Gabriela", VoiceGender.Female)]
    [InlineData("Jessica", VoiceGender.Female)]
    [InlineData("Officer Ramirez", VoiceGender.Male)]
    [InlineData("Lucia", VoiceGender.Female)]
    [InlineData("VICKI", VoiceGender.Female)]
    [InlineData("Nikki", VoiceGender.Female)]
    public void UnknownSurnamesGetAMaleVoiceAndFemaleNamesAFemaleOne(string name, VoiceGender gender) =>
        Assert.Equal(gender, NameGender.Likely(name));

    [Fact]
    public void NewSideCharactersWithUnknownNamesGetMaleVoices()
    {
        var cast = new OmniCast();
        foreach (var name in new[] { "Méndez", "Galecki", "Torres", "Hendricks" })
        {
            var voice = cast.VoiceFor(new SpokenLine("", "", name), out _);
            Assert.Equal(VoiceGender.Male, cast.Find(voice)!.Gender);
        }
    }

    [Fact]
    public void MisreadNamesKeepTheCharactersVoice()
    {
        var cast = new OmniCast();
        cast.Assign("erkek-sert", "Méndez");
        cast.Assign("erkek-genc", "Galecki");
        Assert.Equal("erkek-sert", cast.VoiceFor(new SpokenLine("", "", "MNDEZ"), out _));
        Assert.Equal("erkek-sert", cast.VoiceFor(new SpokenLine("", "", "MENDEZ"), out _));
        Assert.Equal("erkek-genc", cast.VoiceFor(new SpokenLine("", "", "GALÈCKI"), out _));
        // Ana karakterin ayrılmış sesi tek harf farkla başkasına geçmez.
        Assert.NotEqual("jason", cast.VoiceFor(new SpokenLine("", "", "Mason"), out _));
        // Bambaşka ad yeni ses alır.
        Assert.NotEqual("erkek-sert", cast.VoiceFor(new SpokenLine("", "", "Castro"), out _));
    }

    [Fact]
    public void WrongGenderVoicesFromTheOldRuleAreFixedButGroupsAndLeadsStay()
    {
        var cast = new OmniCast();
        cast.Assign("kadin-tatli", "Méndez");
        cast.Assign("erkek-tiz", "Kat");
        cast.Assign("kadin-genc", "In Spanish");
        cast.Assign("kadin-kalin", "Tourists");
        cast.Assign("lucia", "Lucia");
        Assert.True(cast.FixGenders());
        Assert.Equal(VoiceGender.Male, cast.Find(cast.Assignments[OmniCast.Key("Méndez")])!.Gender);
        Assert.Equal(VoiceGender.Female, cast.Find(cast.Assignments[OmniCast.Key("Kat")])!.Gender);
        Assert.Equal("kadin-genc", cast.Assignments[OmniCast.Key("In Spanish")]);
        Assert.Equal("kadin-kalin", cast.Assignments[OmniCast.Key("Tourists")]);
        Assert.Equal("lucia", cast.Assignments[OmniCast.Key("Lucia")]);
        Assert.False(cast.FixGenders());
    }
}
public class KnownGenderTests
{
    [Fact]
    public void ToldGenderBeatsTheNameGuessAndChangesTheVoice()
    {
        var cast = new OmniCast();
        var first = cast.VoiceFor(new SpokenLine("", "", "Andy"), out _);
        Assert.Equal(VoiceGender.Male, cast.Find(first)!.Gender);
        Assert.False(cast.KnowsGender("ANDY"));

        Assert.True(cast.SetGender("Andy", VoiceGender.Female));
        Assert.True(cast.KnowsGender("andy"));
        Assert.Equal(VoiceGender.Female, cast.Find(cast.VoiceFor(new SpokenLine("", "", "Andy"), out _))!.Gender);
        // Açılıştaki düzeltme bilinen cinsiyeti geri çevirmez; kopya da bilgiyi taşır.
        Assert.False(cast.FixGenders());
        Assert.Equal(VoiceGender.Female, cast.Copy().GenderOf("Andy"));
        Assert.False(cast.SetGender("Andy", VoiceGender.Female));
    }

    [Fact]
    public void KnownGenderIsUsedForANewCharacter()
    {
        var cast = new OmniCast();
        cast.SetGender("Sam", VoiceGender.Female);
        Assert.Equal(VoiceGender.Female, cast.Find(cast.VoiceFor(new SpokenLine("", "", "Sam"), out _))!.Gender);
    }

    [Fact]
    public void LeadsKeepTheirVoices()
    {
        var cast = new OmniCast();
        cast.Assign("jason", "Jason");
        cast.SetGender("Jason", VoiceGender.Female);
        Assert.Equal("jason", cast.Assignments["JASON"]);
    }

    [Fact]
    public void GendersSurviveSettingsJson()
    {
        var cast = new OmniCast();
        cast.SetGender("Andy", VoiceGender.Female);
        var back = JsonSerializer.Deserialize<OmniCast>(JsonSerializer.Serialize(cast))!;
        Assert.True(back.KnowsGender("Andy"));
        Assert.Equal(VoiceGender.Female, back.GenderOf("Andy"));
    }
}