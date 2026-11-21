// SPDX-License-Identifier: AGPL-3.0-only

namespace CouchSubs.Translation.Tests;

public class SubtitleSegmenterTests
{
    /// <summary>Çevrilecek parçalar köşeli parantezde, kalanlar olduğu gibi.</summary>
    private static string Render(string text) =>
        string.Concat(SubtitleSegmenter.Split(text).Select(p => p.Translate ? $"[{p.Text}]" : p.Text));

    [Theory]
    [InlineData("Wait!", "[Wait!]")]
    [InlineData("Boy! Focus. The draugr are still coming.", "[Boy!] [Focus.] [The draugr are still coming.]")]
    [InlineData("What is that?! It looks like a door.", "[What is that?!] [It looks like a door.]")]
    [InlineData("\"Run!\" he said. Then nothing.", "[\"Run!\" he said.] [Then nothing.]")]
    [InlineData("I know… but we must go.", "[I know… but we must go.]")]
    [InlineData("Wait... what is that?", "[Wait... what is that?]")]
    [InlineData("Mr. Smith is here. Dr. Jones too.", "[Mr. Smith is here.] [Dr. Jones too.]")]
    [InlineData("No. We go now.", "[No.] [We go now.]")]
    [InlineData("Kratos.", "[Kratos.]")]
    public void SplitsSentences(string text, string expected) => Assert.Equal(expected, Render(text));

    [Theory]
    [InlineData("ATREUS: Father, look over there!", "ATREUS: [Father, look over there!]")]
    [InlineData("ATREUS: Look! KRATOS: Stay behind me.", "ATREUS: [Look!] KRATOS: [Stay behind me.]")]
    [InlineData("SINDRI JR.: Hello there.", "SINDRI JR.: [Hello there.]")]
    [InlineData("Note: this is not a label.", "[Note: this is not a label.]")]
    [InlineData("Kratos: Stay close.", "Kratos: [Stay close.]")]
    [InlineData("Old Man: Who goes there?", "Old Man: [Who goes there?]")]
    [InlineData("Objective: Find the gate.", "[Objective: Find the gate.]")]
    public void KeepsSpeakerLabels(string text, string expected) => Assert.Equal(expected, Render(text));

    [Fact]
    public void JoinsWrappedLines()
    {
        Assert.Equal("[If we do not find the giant before nightfall, we will have to make camp.]",
            Render("If we do not find the giant before nightfall,\nwe will have to make camp."));
    }

    // GTA 6'da okunan gerçek altyazılar: görev ve tuş yazısı konuşmanın son satırına düşüyordu.
    [Theory]
    [InlineData("Parole Officer: Okay...\nHide the narcotics in the shed",
                "Parole Officer: [Okay...]\n[Hide the narcotics in the shed]")]
    [InlineData("Lucia: Whoops, dog!\nFollow Lucia", "Lucia: [Whoops, dog!]\n[Follow Lucia]")]
    [InlineData("Jason: Lucia's ass.\nUse and to let go of the thouaht", "Jason: [Lucia's ass.]\n[Use and to let go of the thouaht]")]
    [InlineData("Lucia: Now, you're gonna get distracted by thoughts,\nHold and to breathe in deeply",
                "Lucia: [Now, you're gonna get distracted by thoughts,]\n[Hold and to breathe in deeply]")]
    [InlineData("Lucia: Nothing! He's just joking around.\nHide the narcotics in the shed\nParole Officer: What was that?",
                "Lucia: [Nothing!] [He's just joking around.]\n[Hide the narcotics in the shed]\nParole Officer: [What was that?]")]
    [InlineData("Kat: Uhh...\nTake your shot", "Kat: [Uhh...]\n[Take your shot]")]
    public void SeparatesOnScreenPromptsFromDialogue(string text, string expected) => Assert.Equal(expected, Render(text));

    // Sarılan konuşma satırı birleşmeye devam eder.
    [Theory]
    [InlineData("Lucia: I don't want to make contact until we have everything set\nup,",
                "Lucia: [I don't want to make contact until we have everything set up,]")]
    [InlineData("Lucia: C'mon. Try it. Unless you're scared to be alone with your\nthoughts...",
                "Lucia: [C'mon.] [Try it.] [Unless you're scared to be alone with your thoughts...]")]
    [InlineData("Lucia: Shit, I gotta get ready for work.\nYou should keep going though.",
                "Lucia: [Shit, I gotta get ready for work.] [You should keep going though.]")]
    [InlineData("Lucia: I'm done.\nLet's go to the\nbeach.", "Lucia: [I'm done.] [Let's go to the beach.]")]
    public void KeepsWrappedDialogueTogether(string text, string expected) => Assert.Equal(expected, Render(text));

    [Fact]
    public void KeepsLineBreaksBetweenSpeakers()
    {
        Assert.Equal("ATREUS: [Father, look!]\nKRATOS: [Stay behind me.]",
            Render("ATREUS: Father, look!\r\nKRATOS: Stay behind me."));
        Assert.Equal("- [Who are you?]\n- [A friend.]", Render("- Who are you?\n- A friend."));
    }

    [Theory]
    [InlineData("...", "...")]
    [InlineData("?!", "?!")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    public void DoesNotTranslatePiecesWithoutLetters(string text, string expected) => Assert.Equal(expected, Render(text));

    [Theory]
    [InlineData("THE GATE WILL NOT HOLD MUCH LONGER.", "The gate will not hold much longer.")]
    [InlineData("I KNOW, BUT I CAN'T.", "I know, but I can't.")]
    [InlineData("WAIT!", "WAIT!")]
    [InlineData("KRATOS.", "KRATOS.")]
    [InlineData("Who are you?", "Who are you?")]
    [InlineData("NASA is here.", "NASA is here.")]
    public void NormalizesAllCapsSentences(string sentence, string expected) =>
        Assert.Equal(expected, SubtitleSegmenter.NormalizeCase(sentence));

    [Fact]
    public void KnownNamesStayCapitalized() =>
        Assert.Equal("The gate will not hold, Atreus.",
            SubtitleSegmenter.NormalizeCase("THE GATE WILL NOT HOLD, ATREUS.", new HashSet<string> { "atreus" }));
}
