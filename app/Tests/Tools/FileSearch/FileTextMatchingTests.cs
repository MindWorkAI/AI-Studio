using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

namespace AIStudio.Tests.Tools.FileSearch;

/// <summary>
/// Checks how Search In File compares a phrase with the text of a file: regardless of case, of how a character is
/// composed, and of the whitespace between words, but never by taking one letter for another.
/// </summary>
[TestFixture]
public sealed class FileTextMatchingTests
{
    [TestCase("Die KÜNDIGUNG erfolgt", "kündigung", 4, 13)]
    [TestCase("ЖУРНАЛ und журнал", "Журнал", 0, 6)]
    [TestCase("Café ÉTÉ", "été", 5, 8)]
    [TestCase("東京は日本の首都", "日本", 3, 5)]
    [TestCase("저는 한국어를 배워요", "한국어", 3, 6)]
    [TestCase("Sie wohnt in Łódź, nicht in Lodz", "łódź", 13, 17)]
    public void CaseDoesNotMatterInAnyScript(string text, string phrase, int start, int end)
    {
        var match = Find(text, phrase).First();

        Assert.That(new[] { match.Start, match.End }, Is.EqualTo(new[] { start, end }));
    }

    [Test]
    public void AComposedLetterFindsADecomposedOneAndTheOtherWayAround()
    {
        const string DECOMPOSED = "Ku\u0308ndigung";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Find($"Die {DECOMPOSED} erfolgt", "Kündigung").Select(match => new[] { match.Start, match.End }), Is.EqualTo(new[] { new[] { 4, 14 } }), "The match covers the decomposed letter whole, as the file holds it.");
            Assert.That(Find("Die Kündigung erfolgt", DECOMPOSED), Has.Count.EqualTo(1));
        }
    }

    [TestCase("Die Kundigung erfolgt", "Kündigung")]
    [TestCase("Die Kündigung erfolgt", "Kundigung")]
    [TestCase("Wir wohnen in Lodz", "Łódź")]
    public void ALetterIsNeverTakenForAnother(string text, string phrase)
    {
        Assert.That(Find(text, phrase), Is.Empty);
    }

    [Test]
    public void AnyRunOfWhitespaceMatchesAnyOther()
    {
        const string TEXT = "Die\n  Kündigung\r\n\terfolgt schriftlich";

        var match = Find(TEXT, "  die kündigung   erfolgt ").Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TEXT[match.Start..match.End], Is.EqualTo("Die\n  Kündigung\r\n\terfolgt"), "The match ends at the last letter of the phrase, as the file holds it.");
            Assert.That(FileTextMatching.NormalizePhrase("  die   kündigung\terfolgt "), Is.EqualTo("die kündigung erfolgt"));
        }
    }

    [Test]
    public void ASoftHyphenInsideAWordDoesNotHideIt()
    {
        Assert.That(Find("Die Kün\u00ADdigung erfolgt", "Kündigung"), Has.Count.EqualTo(1), "Word files and web pages hide soft hyphens inside words, where a line may break.");
    }

    [Test]
    public void TheMatchesOfSeveralPhrasesComeInTheOrderOfTheText()
    {
        var matches = FileTextMatching.Find("Laufzeit, dann Kündigung, dann Laufzeitende, laufzeitlaufzeit", [FileTextMatching.NormalizePhrase("Kündigung"), FileTextMatching.NormalizePhrase("Laufzeit")]);

        Assert.That(matches.Select(match => new[] { match.Start, match.PhraseIndex }), Is.EqualTo(new[] { new[] { 0, 1 }, new[] { 15, 0 }, new[] { 31, 1 }, new[] { 45, 1 }, new[] { 53, 1 } }), "Matches of one phrase do not overlap, but follow each other.");
    }

    [TestCase("Kündigung", true)]
    [TestCase("日本", true)]
    [TestCase("\u00AD", false)]
    [TestCase("\u200B\u00AD", false)]
    [TestCase("", false)]
    public void APhraseOfIgnoredCharactersIsNoPhrase(string phrase, bool expected)
    {
        Assert.That(FileTextMatching.IsSearchable(FileTextMatching.NormalizePhrase(phrase)), Is.EqualTo(expected), "It would match everywhere without matching anything.");
    }

    private static IReadOnlyList<FileTextMatch> Find(string text, string phrase) => FileTextMatching.Find(text, [FileTextMatching.NormalizePhrase(phrase)]);
}