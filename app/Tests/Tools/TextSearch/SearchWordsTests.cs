using System.Text;

using AIStudio.Tools.TextSearch;

namespace AIStudio.Tests.Tools.TextSearch;

/// <summary>
/// Checks that the words of a query and those of an entry meet, however each side writes them.
/// </summary>
[TestFixture]
public sealed class SearchWordsTests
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
        Assert.That(SearchWords.Split(oneForm), Is.EqualTo(SearchWords.Split(otherForm)));
    }

    [TestCase("address")]
    [TestCase("status")]
    [TestCase("analysis")]
    [TestCase("bus")]
    [TestCase("data")]
    public void AWordWhichIsNoPluralStaysAsItIs(string word)
    {
        Assert.That(SearchWords.Split(word), Is.EqualTo(new[] { word }));
    }

    [Test]
    public void TheNameOfAFunctionOrAParameterFallsIntoItsWords()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(SearchWords.Split("read_web_page"), Is.EqualTo(new[] { "read", "web", "page" }));
            Assert.That(SearchWords.Split("mailKey"), Is.EqualTo(new[] { "mail", "key" }));
        }
    }

    [Test]
    public void AnUmlautMeetsItselfHoweverItIsWritten()
    {
        var composed = "Postfächer".Normalize(NormalizationForm.FormC);
        var decomposed = composed.Normalize(NormalizationForm.FormD);

        Assert.That(decomposed, Is.Not.EqualTo(composed), "Otherwise the test shows nothing.");
        Assert.That(SearchWords.Split(decomposed), Is.EqualTo(SearchWords.Split(composed)));
    }

    [Test]
    public void WordsWhichSayNothingAboutTheQuestionDisappear()
    {
        Assert.That(SearchWords.Split("Ich möchte mit dem Tool eine Datei lesen, please use the tool"), Is.EqualTo(SearchWords.Split("möchte Datei lesen")));
    }

    [TestCase("")]
    [TestCase("  \n")]
    [TestCase("?! - _")]
    public void ATextWithoutWordsHasNone(string text)
    {
        Assert.That(SearchWords.Split(text), Is.Empty);
    }
}