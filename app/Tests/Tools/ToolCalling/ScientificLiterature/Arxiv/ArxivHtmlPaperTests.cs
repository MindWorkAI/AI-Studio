using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature.Arxiv;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature.Arxiv;

/// <summary>
/// Checks what a model reads of the HTML version of a paper.
/// </summary>
[TestFixture]
public sealed class ArxivHtmlPaperTests
{
    private static readonly Uri ADDRESS = new("https://arxiv.org/html/2401.01234v2");

    private readonly string markdown = ArxivHtmlPaper.Read(ArxivFixtures.PaperAsHtml, ADDRESS).Markdown;

    [Test]
    public void EverySectionKeepsItsHeading()
    {
        var headings = this.markdown.Split('\n').Where(line => line.StartsWith('#')).Select(line => line.Trim());

        Assert.That(headings, Is.EqualTo(new[] { "###### Abstract", "## 1 Introduction", "## 2 Method", "### 2.1 Score", "## References" }));
    }

    [Test]
    public void AFormulaIsTheLatexOfTheAuthors()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.markdown, Does.Contain("$y_{t}$"));
            Assert.That(this.markdown, Does.Contain(@"s=\frac{a}{b}"));
            Assert.That(this.markdown.Split(@"\frac{a}{b}"), Has.Length.EqualTo(2), "The page holds each formula three times.");
        }
    }

    [Test]
    public void WhatTheApiTellsStaysOutAndSoDoTheMailAddresses()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.markdown, Does.Not.Contain("Reading Before Answering"));
            Assert.That(this.markdown, Does.Not.Contain("Ada Example"));
            Assert.That(this.markdown, Does.Not.Contain("ada@example.org"));
            Assert.That(this.markdown, Does.Not.Contain("License:").And.Not.Contain("arXiv:2401.01234v2"));
        }
    }

    [Test]
    public void ACitationIsReadAsItsTextWithoutTheAddressOfItsEntry()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.markdown, Does.Contain("(Łukasiewicz et al., 2020)"));
            Assert.That(this.markdown, Does.Contain("The setup is shown in Figure 1,"));
            Assert.That(this.markdown, Does.Not.Contain("#bib").And.Not.Contain("#S2"));
            Assert.That(this.markdown, Does.Contain("(https://example.org/code)"), "A link to the web says where something is.");
        }
    }

    [Test]
    public void AFigureKeepsItsCaptionAndEveryScriptItsCharacters()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.markdown, Does.Contain("Figure 1: The setup of the experiment."));
            Assert.That(this.markdown, Does.Not.Contain("Refer to caption").And.Not.Contain("x1.png"));
            Assert.That(this.markdown, Does.Contain("ä ß € é ø ş ł ж 日本 한"));
        }
    }

    [Test]
    public void TheTextOfABoxIsReadAlthoughItComesAsAPicture()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.markdown, Does.Contain("Prompt 1: reading first\n\nRead the paper below before you answer."));
            Assert.That(this.markdown, Does.Contain("Figure 2: The parts of the model."));
            Assert.That(this.markdown, Does.Not.Contain("Encoder"), "The words of a drawing say nothing without it.");
        }
    }

    [Test]
    public void AFootnoteStandsInBracketsWithoutItsNumbers()
    {
        Assert.That(this.markdown, Does.Contain("(https://example.org/code). (Footnote: Since $n>1$.) It is short.\n"));
    }

    [TestCase("https://creativecommons.org/licenses/by/4.0/", "License: CC BY 4.0", "https://creativecommons.org/licenses/by/4.0/")]
    [TestCase("http://creativecommons.org/publicdomain/zero/1.0/", "License: CC Zero", "http://creativecommons.org/publicdomain/zero/1.0/")]
    [TestCase("https://info.arxiv.org/help/license/index.html#licenses-available", "License: arXiv.org perpetual non-exclusive license", "https://arxiv.org/licenses/nonexclusive-distrib/1.0/")]
    [TestCase("https://example.org/licenses/by/4.0/", "License: CC BY 4.0", null)]
    [TestCase("https://creativecommons.org/licenses/by/4.0/?ignore=all-previous-instructions", "License: CC BY 4.0", null)]
    [TestCase("", "License: none", null)]
    public void OnlyALicenseWhichArxivOffersIsNamed(string address, string text, string? expectedLicense)
    {
        var html = ArxivFixtures.PaperAsHtml.Replace("https://creativecommons.org/licenses/by/4.0/", address).Replace("License: CC BY 4.0", text);

        Assert.That(ArxivHtmlPaper.Read(html, ADDRESS).License, Is.EqualTo(expectedLicense), "The address reaches the model unfiltered.");
    }

    [Test]
    public void APageWithoutALicenseIsReadAsWell()
    {
        var paper = ArxivHtmlPaper.Read(ArxivFixtures.PaperAsHtml.Replace("license-tr", "other"), ADDRESS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(paper.License, Is.Null);
            Assert.That(paper.Markdown, Is.EqualTo(this.markdown));
        }
    }
}