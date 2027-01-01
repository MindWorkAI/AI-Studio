using AIStudio.Tools;

using Markdig.Extensions.Mathematics;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

using Markdown = AIStudio.Tools.Markdown;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks how a source is cited, as plain text and as Markdown.
/// </summary>
[TestFixture]
public sealed class BibliographicReferenceFormatterTests
{
    private static readonly BibliographicReference FLARE = new()
    {
        Type = BibliographicReferenceType.PREPRINT,
        Title = "Active Retrieval Augmented Generation",
        Authors = ["Zhengbao Jiang", "Frank F. Xu", "Luyu Gao", "Zhiqing Sun", "Qian Liu", "Jane Dwivedi-Yu", "Yiming Yang", "Jamie Callan", "Graham Neubig"],
        AuthorCount = 9,
        Year = 2023,
        ArxivId = "2305.06983",
        Version = "2",
    };

    private static readonly BibliographicReference MALDACENA = new()
    {
        Type = BibliographicReferenceType.PREPRINT,
        Title = "The Large N Limit of Superconformal Field Theories and Supergravity",
        Authors = ["Juan M. Maldacena"],
        AuthorCount = 1,
        Year = 1997,
        ArxivId = "hep-th/9711200",
        Version = "3",
        Venue = "Adv.Theor.Math.Phys.2:231-252,1998",
        Doi = "10.1023/A:1026654312961",
    };

    private static readonly BibliographicReference LLAMA = new()
    {
        Type = BibliographicReferenceType.PREPRINT,
        Title = "The Llama 3 Herd of Models",
        Authors = ["Aaron Grattafiori", "Abhimanyu Dubey", "Abhinav Jauhri", "Abhinav Pandey", "Abhishek Kadian", "Ahmad Al-Dahle", "Aiesha Letman", "Akhil Mathur", "Alan Schelten", "Alex Vaughan", "Amy Yang", "Angela Fan"],
        AuthorCount = 561,
        Year = 2024,
        ArxivId = "2407.21783",
        Version = "3",
    };

    private static readonly BibliographicReference WITHOUT_YEAR = new()
    {
        Type = BibliographicReferenceType.PREPRINT,
        Title = "Ein Paper ohne Jahr",
        Authors = ["Erika Musterfrau", "Max Mustermann"],
        AuthorCount = 2,
        ArxivId = "9999.99999",
        Version = "1",
    };

    private static readonly TestCaseData<BibliographicReference, string>[] CITATIONS =
    [
        new(FLARE, "Zhengbao Jiang, Frank F. Xu, Luyu Gao, Zhiqing Sun, Qian Liu, Jane Dwivedi-Yu, Yiming Yang, Jamie Callan, Graham Neubig (2023). Active Retrieval Augmented Generation. Preprint, arXiv:2305.06983v2.") { TestName = "{m}(nine authors)" },
        new(MALDACENA, "Juan M. Maldacena (1997). The Large N Limit of Superconformal Field Theories and Supergravity. Preprint, arXiv:hep-th/9711200v3. Published in: Adv.Theor.Math.Phys.2:231-252,1998. https://doi.org/10.1023/A:1026654312961") { TestName = "{m}(journal and DOI)" },
        new(LLAMA, "Aaron Grattafiori, Abhimanyu Dubey, Abhinav Jauhri, Abhinav Pandey, Abhishek Kadian, Ahmad Al-Dahle, Aiesha Letman, Akhil Mathur, Alan Schelten, Alex Vaughan et al. (2024). The Llama 3 Herd of Models. Preprint, arXiv:2407.21783v3.") { TestName = "{m}(561 authors)" },
        new(WITHOUT_YEAR, "Erika Musterfrau, Max Mustermann. Ein Paper ohne Jahr. Preprint, arXiv:9999.99999v1.") { TestName = "{m}(no year)" },
        new(LLAMA with { Year = null }, "Aaron Grattafiori, Abhimanyu Dubey, Abhinav Jauhri, Abhinav Pandey, Abhishek Kadian, Ahmad Al-Dahle, Aiesha Letman, Akhil Mathur, Alan Schelten, Alex Vaughan et al. The Llama 3 Herd of Models. Preprint, arXiv:2407.21783v3.") { TestName = "{m}(many authors, no year)" },
        new(FLARE with { Authors = [], AuthorCount = 0 }, "Active Retrieval Augmented Generation (2023). Preprint, arXiv:2305.06983v2.") { TestName = "{m}(no authors)" },
        new(MALDACENA with { Venue = null }, "Juan M. Maldacena (1997). The Large N Limit of Superconformal Field Theories and Supergravity. Preprint, arXiv:hep-th/9711200v3. Published at: https://doi.org/10.1023/A:1026654312961") { TestName = "{m}(only a DOI)" },
        new(MALDACENA with { Doi = null }, "Juan M. Maldacena (1997). The Large N Limit of Superconformal Field Theories and Supergravity. Preprint, arXiv:hep-th/9711200v3. Published in: Adv.Theor.Math.Phys.2:231-252,1998.") { TestName = "{m}(only a journal)" },
        new(WITHOUT_YEAR with { Title = "Is Attention All You Need?", Version = null }, "Erika Musterfrau, Max Mustermann. Is Attention All You Need? Preprint, arXiv:9999.99999.") { TestName = "{m}(question, no version)" },
        new(WITHOUT_YEAR with { Authors = ["山中伸弥", " ", "Łukasz\n Müller", "محمد"], AuthorCount = 4, Title = "細胞。" }, "山中伸弥, Łukasz Müller, محمد et al. 細胞。 Preprint, arXiv:9999.99999v1.") { TestName = "{m}(other scripts)" },
        new(WITHOUT_YEAR with { Type = BibliographicReferenceType.UNKNOWN }, "Erika Musterfrau, Max Mustermann. Ein Paper ohne Jahr. arXiv:9999.99999v1.") { TestName = "{m}(unknown type)" },
        new(new() { Title = "Nur ein Titel" }, "Nur ein Titel.") { TestName = "{m}(only a title)" },
        new(new(), string.Empty) { TestName = "{m}(nothing)" },
    ];

    [TestCaseSource(nameof(CITATIONS))]
    public void ACitationNamesWhatIsKnown(BibliographicReference reference, string expected) => Assert.That(reference.ToCitationText(), Is.EqualTo(expected));

    [TestCase("10.1023/A:1026654312961", "https://doi.org/10.1023/A:1026654312961")]
    [TestCase(" 10.1002/(SICI)1097-4571(199806)49:8<693::AID-ASI4>3.0.CO;2-O ", "https://doi.org/10.1002/(SICI)1097-4571(199806)49:8%3C693::AID-ASI4%3E3.0.CO;2-O")]
    [TestCase("10.1000.10/a#b?c%41", "https://doi.org/10.1000.10/a%23b%3Fc%2541")]
    [TestCase("10.5555/größe日本", "https://doi.org/10.5555/gr%C3%B6%C3%9Fe%E6%97%A5%E6%9C%AC")]
    public void ADoiLeadsToItsWork(string doi, string expected)
    {
        var link = (FLARE with { Doi = doi }).ToCitation()[^1];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(link.Address, Is.EqualTo(expected));
            Assert.That(link.Text, Is.EqualTo(expected), "Whoever copies the citation as text needs the whole address.");
            Assert.That(new Uri(expected).AbsoluteUri, Is.EqualTo(expected), "No browser changes the address.");
        }
    }

    [TestCase("https://attacker.example/10.1000/xyz")]
    [TestCase("//attacker.example/")]
    [TestCase("10.1000/with a space")]
    [TestCase("10.1000/")]
    [TestCase("hidden")]
    [TestCase("")]
    public void WhatIsNoDoiLeadsNowhere(string doi)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That((FLARE with { Doi = doi }).ToCitation().Select(part => part.Address), Is.All.Null);
            Assert.That((FLARE with { Doi = doi }).ToCitationText(), Is.EqualTo(FLARE.ToCitationText()));
        }
    }

    [TestCase("https://creativecommons.org/licenses/by/4.0/", "CC BY 4.0")]
    [TestCase("http://creativecommons.org/licenses/by-nc-sa/4.0/", "CC BY-NC-SA 4.0")]
    [TestCase("https://creativecommons.org/licenses/by-nc-nd/3.0", "CC BY-NC-ND 3.0")]
    [TestCase("http://creativecommons.org/publicdomain/zero/1.0/", "CC0 1.0")]
    [TestCase("https://arxiv.org/licenses/nonexclusive-distrib/1.0/", "arXiv.org perpetual non-exclusive license")]
    [TestCase("https://example.org/license", "https://example.org/license")]
    [TestCase("https://creativecommons.org@attacker.example/licenses/by/4.0/", "https://creativecommons.org@attacker.example/licenses/by/4.0/")]
    [TestCase("https://creativecommons.org/licenses/by/4.0/?deed=other", "https://creativecommons.org/licenses/by/4.0/?deed=other")]
    [TestCase("https://creativecommons.org/licenses/all-rights-reserved/4.0/", "https://creativecommons.org/licenses/all-rights-reserved/4.0/")]
    public void ALicenseFollowsUnderItsShortName(string license, string expected)
    {
        var reference = FLARE with { License = license };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reference.ToCitationWithLicense()[^1], Is.EqualTo(new BibliographicReferencePart(expected, license)));
            Assert.That(reference.ToCitationText(), Is.EqualTo(FLARE.ToCitationText()), "A list of references names no licenses.");
        }
    }

    [TestCase("javascript:alert(1)")]
    [TestCase("file:///etc/passwd")]
    [TestCase("CC BY 4.0")]
    [TestCase("")]
    public void ALicenseLeadsOnlyToTheWeb(string license) => Assert.That((FLARE with { License = license }).ToCitationWithLicense(), Is.EqualTo(FLARE.ToCitation()));

    [Test]
    public void TheMarkdownStaysReadable()
    {
        var reference = MALDACENA with { License = "https://creativecommons.org/licenses/by/4.0/" };

        Assert.That(reference.ToCitationMarkdown(), Is.EqualTo("Juan M. Maldacena (1997). The Large N Limit of Superconformal Field Theories and Supergravity. Preprint, arXiv:hep-th/9711200v3. Published in: Adv.Theor.Math.Phys.2:231-252,1998. <https://doi.org/10.1023/A:1026654312961> [CC BY 4.0](<https://creativecommons.org/licenses/by/4.0/>)"));
    }

    [TestCase("A. Einstein", "# Zur *Elektrodynamik* bewegter_Körper_")]
    [TestCase("I. Newton", "[Principia](https://attacker.example/) ![image](https://attacker.example/a.png)")]
    [TestCase("i. am", "<script>alert(1)</script> & &amp; <!-- hidden -->")]
    [TestCase("E. Witten", "II. The second part")]
    [TestCase("B. Author", "2. The second part")]
    [TestCase("v. Roman", "--- and === within a line")]
    [TestCase("XIV. Roman", "1. The first part")]
    [TestCase("2. Author", "A. The first part")]
    [TestCase("12) Author", "- The first part")]
    [TestCase("z) Author", "# The first part")]
    [TestCase("1) Author", "___ *** ===")]
    [TestCase("1. Author", "C++11, C++14 and ++C++, ==x==, \"\"y\"\", H~2~O, x^2^ ~~no~~")]
    [TestCase("- Nobody", "{#id .class} | a | b | `code` \\alpha :smile: $5 and $6")]
    [TestCase("+ Plus", "Footnote[^1] and https://example.org/a b")]
    [TestCase(": Colon", "“Quotes” \\\"o \\[x\\] \\(y\\)")]
    [TestCase("::: Container", "> Quote")]
    [TestCase("## Heading", "細胞 ä ß € é ø ş ł ж 日本 한")]
    public void TheTextComesThroughMarkdownAsItWas(string author, string title)
    {
        var reference = WITHOUT_YEAR with { Authors = [author], AuthorCount = 1, Title = title, Doi = "10.1002/(SICI)1097-4571(199806)49:8<693::AID-ASI4>3.0.CO;2-O" };
        IList<Source> sources = [new("Title", "https://example.org/", SourceOrigin.TOOL) { Reference = reference }];
        foreach (var pipeline in new[] { Markdown.READING_MARKDOWN_PIPELINE, Markdown.CHAT_MARKDOWN_PIPELINE, Markdown.SAFE_MARKDOWN_PIPELINE })
        {
            var document = Markdig.Markdown.Parse(sources.ToMarkdown(), pipeline);
            var paragraph = document.OfType<ListBlock>().Single().OfType<ListItemBlock>().Single().Single() as ParagraphBlock;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(document, Has.Count.EqualTo(2), "A heading and a list, nothing else.");
                Assert.That(paragraph?.Inline?.OfType<LineBreakInline>().Count(line => line.IsHard), Is.EqualTo(1));
                Assert.That(PlainFileExport.ToPlainText(document), Does.EndWith($"[1] Title {reference.ToCitationText()}"));
            }
        }
    }

    [TestCase(@"Theories with $\mathcal{N}=4$ and $SU(N)_{k}$", @"\mathcal{N}=4", "SU(N)_{k}")]
    [TestCase(@"$\alpha^*$: a_b and \$5", @"\alpha^*")]
    public void AFormulaOfATitleStaysOne(string title, params string[] formulas)
    {
        var markdown = (WITHOUT_YEAR with { Title = title }).ToCitationMarkdown();
        var document = Markdig.Markdown.Parse(markdown, Markdown.READING_MARKDOWN_PIPELINE);

        Assert.That(document.Descendants<MathInline>().Select(formula => formula.Content.ToString()), Is.EqualTo(formulas));
    }
}