using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature.Arxiv;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature.Arxiv;

/// <summary>
/// Checks what AI Studio reads from an answer of the API of arXiv.
/// </summary>
[TestFixture]
public sealed class ArxivFeedReaderTests
{
    [Test]
    public void ASearchBringsItsPapersInOrder()
    {
        var result = ArxivFeedReader.Read(ArxivFixtures.Search);
        var paper = result.Publications[0];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.TotalCount, Is.EqualTo(35));
            Assert.That(result.Publications, Has.Count.EqualTo(3));
            Assert.That(paper.Id, Is.EqualTo("arxiv:2305.06983v2"));
            Assert.That(paper.Address, Is.EqualTo("https://arxiv.org/abs/2305.06983v2"));
            Assert.That(paper.Title, Is.EqualTo("Active Retrieval Augmented Generation"));
            Assert.That(paper.Authors, Has.Count.EqualTo(9));
            Assert.That(paper.Authors[5], Is.EqualTo("Jane Dwivedi-Yu"));
            Assert.That(paper.Year, Is.EqualTo(2023));
            Assert.That(paper.IsPreprint, Is.True);
            Assert.That(paper.Type, Is.EqualTo(BibliographicReferenceType.PREPRINT));
            Assert.That(paper.ArxivId, Is.EqualTo("2305.06983"));
            Assert.That(paper.Version, Is.EqualTo("2"));
            Assert.That(paper.Venue, Is.Null, "The comment of the authors names a conference, but anything may stand there.");
            Assert.That(paper.Doi, Is.Null);
            Assert.That(paper.Abstract, Does.StartWith("Despite the remarkable ability").And.EndsWith("https://github.com/jzbjyb/FLARE."));
            Assert.That(result.Publications[1].Id, Is.EqualTo("arxiv:2406.12534v4"));
        }
    }

    [Test]
    public void APaperOfAJournalIsNoPreprint()
    {
        var paper = ArxivFeedReader.Read(ArxivFixtures.PaperWithJournal).Publications.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(paper.Id, Is.EqualTo("arxiv:hep-th/9711200v3"));
            Assert.That(paper.Address, Is.EqualTo("https://arxiv.org/abs/hep-th/9711200v3"));
            Assert.That(paper.Year, Is.EqualTo(1997), "The year is that of the first version, not of the latest one.");
            Assert.That(paper.Venue, Is.EqualTo("Adv.Theor.Math.Phys.2:231-252,1998"));
            Assert.That(paper.Doi, Is.EqualTo("10.1023/A:1026654312961"));
            Assert.That(paper.IsPreprint, Is.False);
            Assert.That(paper.Type, Is.EqualTo(BibliographicReferenceType.PREPRINT), "The model still reads the version of the authors, so nobody may cite it as the one of the journal.");
            Assert.That(paper.ArxivId, Is.EqualTo("hep-th/9711200"));
            Assert.That(paper.Version, Is.EqualTo("3"));
            Assert.That(paper.Abstract, Does.StartWith("We show that the large $N$ limit"), "The formulas stay as the authors wrote them.");
        }
    }

    [Test]
    public void ASearchWithoutPapersIsNoError()
    {
        var result = ArxivFeedReader.Read(ArxivFixtures.NothingFound);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Publications, Is.Empty);
            Assert.That(result.TotalCount, Is.Zero);
        }
    }

    [Test]
    public void TextsOfEveryScriptAreReadOnASingleLine()
    {
        var paper = ArxivFeedReader.Read(Feed("""
                                              <entry>
                                                <id>http://arxiv.org/abs/2401.00001v1</id>
                                                <title>Zur Schrödinger-Gleichung:
                                                  日本語 &amp; ελληνικά</title>
                                                <summary>  First line
                                              second line.</summary>
                                                <published>2023-12-31T23:30:00-02:00</published>
                                                <author><name> Łukasz Müller</name></author>
                                                <author><name></name></author>
                                                <author><name>山中伸弥</name></author>
                                                <arxiv:doi>10.1000/first 10.1000/erratum</arxiv:doi>
                                              </entry>
                                              """)).Publications.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(paper.Title, Is.EqualTo("Zur Schrödinger-Gleichung: 日本語 & ελληνικά"));
            Assert.That(paper.Abstract, Is.EqualTo("First line second line."));
            Assert.That(paper.Authors, Is.EqualTo(new[] { "Łukasz Müller", "山中伸弥" }));
            Assert.That(paper.Year, Is.EqualTo(2024), "arXiv counts in UTC.");
            Assert.That(paper.Doi, Is.EqualTo("10.1000/first"));
        }
    }

    [Test]
    public void WhateverIsNoListOfPapersIsRefusedWithoutItsText()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(RefusalOf(ArxivFixtures.Error), Is.EqualTo("The answer holds an entry which is no paper."));
            Assert.That(RefusalOf(string.Empty), Is.EqualTo("The answer is no XML document."));
            Assert.That(RefusalOf("Rate exceeded."), Is.EqualTo("The answer is no XML document."));
            Assert.That(RefusalOf("<html><body>Down for maintenance</body></html>"), Is.EqualTo("The answer is no feed with search results."));
        }
    }

    [Test]
    public void AnAnswerCannotDefineEntities()
    {
        Assert.That(RefusalOf("""<!DOCTYPE feed [<!ENTITY secret SYSTEM "file:///etc/passwd">]><feed xmlns="http://www.w3.org/2005/Atom"><title>&secret;</title></feed>"""), Is.EqualTo("The answer is no XML document."));
    }

    private static string RefusalOf(string xml) => Assert.Throws<FormatException>(() => ArxivFeedReader.Read(xml))!.Message;

    private static string Feed(string entries) => $"""<feed xmlns:opensearch="http://a9.com/-/spec/opensearch/1.1/" xmlns:arxiv="http://arxiv.org/schemas/atom" xmlns="http://www.w3.org/2005/Atom"><opensearch:totalResults>1</opensearch:totalResults>{entries}</feed>""";
}