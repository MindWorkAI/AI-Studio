using System.Text;

using AIStudio.Tools.ToolCallingSystem.ToolSearch;

namespace AIStudio.Tests.Tools.ToolCalling.ToolSearch;

/// <summary>
/// Checks that the words of a query and those of a tool meet, however each side writes them.
/// </summary>
[TestFixture]
public sealed class ToolSearchWordsTests
{
    [TestCase("mails", "mail")]
    [TestCase("mailboxes", "mailbox")]
    [TestCase("queries", "query")]
    [TestCase("images", "image")]
    [TestCase("reading", "read")]
    [TestCase("creating", "create")]
    [TestCase("Dateien", "Datei")]
    [TestCase("Tabellen", "Tabelle")]
    [TestCase("Dokumente", "Dokument")]
    [TestCase("Bilder", "Bild")]
    [TestCase("suchen", "Suche")]
    [TestCase("E-Mails", "mail")]
    public void TwoFormsOfAWordMeet(string oneForm, string otherForm)
    {
        Assert.That(ToolSearchWords.Split(oneForm), Is.EqualTo(ToolSearchWords.Split(otherForm)));
    }

    [TestCase("address")]
    [TestCase("status")]
    [TestCase("analysis")]
    [TestCase("bus")]
    [TestCase("data")]
    public void AWordWhichIsNoPluralStaysAsItIs(string word)
    {
        Assert.That(ToolSearchWords.Split(word), Is.EqualTo(new[] { word }));
    }

    [Test]
    public void TheNameOfAFunctionOrAParameterFallsIntoItsWords()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ToolSearchWords.Split("read_web_page"), Is.EqualTo(new[] { "read", "web", "page" }));
            Assert.That(ToolSearchWords.Split("mailKey"), Is.EqualTo(new[] { "mail", "key" }));
        }
    }

    [Test]
    public void AnUmlautMeetsItselfHoweverItIsWritten()
    {
        var composed = "Postfächer".Normalize(NormalizationForm.FormC);
        var decomposed = composed.Normalize(NormalizationForm.FormD);

        Assert.That(decomposed, Is.Not.EqualTo(composed), "Otherwise the test shows nothing.");
        Assert.That(ToolSearchWords.Split(decomposed), Is.EqualTo(ToolSearchWords.Split(composed)));
    }

    [Test]
    public void WordsWhichSayNothingAboutAToolDisappear()
    {
        Assert.That(ToolSearchWords.Split("Ich möchte mit dem Tool eine Datei lesen, please use the tool"), Is.EqualTo(ToolSearchWords.Split("möchte Datei lesen")));
    }

    [TestCase("")]
    [TestCase("  \n")]
    [TestCase("?! - _")]
    public void ATextWithoutWordsHasNone(string text)
    {
        Assert.That(ToolSearchWords.Split(text), Is.Empty);
    }
}