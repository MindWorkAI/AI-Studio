using AIStudio.Tools;

using Markdig.Syntax;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks how the list of sources reads once it is written out as Markdown.
/// </summary>
/// <remarks>
/// The sources are the one part of an answer which AI Studio writes itself, and since v26.9.1 they
/// no longer stay in the chat: they travel into every exported document and into the clipboard. A
/// number which starts over per group, or a title which breaks out of the link it sits in, is then
/// in a file somebody sends on. Nothing here asserts on the wording of a heading: I18N is
/// process-wide state without a reset, so an Init somewhere else would decide whether these pass.
/// </remarks>
[TestFixture]
public sealed class SourceExtensionsTests
{
    [Test]
    public void TheGroupsKeepTheirOrderAndTheNumbersRunThrough()
    {
        // Mixed on purpose, so that the order of the output cannot come from the order of the input:
        IList<Source> sources =
        [
            new("Handbook", "https://example.org/handbook", SourceOrigin.RAG),
            new("Search result", "https://example.org/search", SourceOrigin.TOOL),
            new("Cited by the model", "https://example.org/cited", SourceOrigin.LLM),
        ];

        Assert.That(EntriesOf(sources.ToMarkdown()), Is.EqualTo(new[]
        {
            "- [1] [Cited by the model](<https://example.org/cited>)",
            "- [2] [Search result](<https://example.org/search>)",
            "- [3] [Handbook](<https://example.org/handbook>)",
        }), "What the AI cited comes first, then what the tools read, then what the data providers gave -- and a reader can follow the numbers straight down the list.");
    }

    /// <remarks>
    /// The export must not change for a source nobody can cite, so this compares every character.
    /// </remarks>
    [Test]
    public void OnlyACitableSourceGetsACitationBelowItsTitle()
    {
        var reference = new BibliographicReference { Type = BibliographicReferenceType.PREPRINT, Title = "A survey", Authors = ["Erika Musterfrau"], AuthorCount = 1, Year = 2023, ArxivId = "2305.06983", Version = "2", License = "https://creativecommons.org/licenses/by/4.0/" };
        IList<Source> sources =
        [
            new("A survey (Web version: 1 Introduction)", "https://example.org/abs/1", SourceOrigin.TOOL) { Reference = reference },
            new("Web page", "https://example.org/page", SourceOrigin.TOOL),
            new("Nothing known", "https://example.org/unknown", SourceOrigin.TOOL) { Reference = new() },
        ];

        Assert.That(sources.ToMarkdown(), Is.EqualTo(string.Join('\n',
            $"## {sources.GroupSources()[0].Heading}",
            "- [1] [A survey (Web version: 1 Introduction)](<https://example.org/abs/1>)  ",
            "  Erika Musterfrau (2023). A survey. Preprint, arXiv:2305.06983v2. [CC BY 4.0](<https://creativecommons.org/licenses/by/4.0/>)",
            "- [2] [Web page](<https://example.org/page>)",
            "- [3] [Nothing known](<https://example.org/unknown>)",
            string.Empty)));
    }

    [TestCase(FileExportFormat.HTML, "-->")]
    [TestCase(FileExportFormat.LATEX, "%")]
    public void ACitationStaysWithinTheCommentOfAFile(FileExportFormat format, string mark)
    {
        IList<Source> sources = [new("A survey", "https://example.org/abs/1", SourceOrigin.TOOL) { Reference = new() { Title = "From --> to --!> there", Authors = ["Erika Musterfrau"], AuthorCount = 1, Doi = "10.1000/a-->b" } }];
        format.TryToComment(sources.ToExportMarkdown(), out var comment);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(comment, Does.Contain("Erika Musterfrau"));
            if (format is FileExportFormat.HTML)
                Assert.That(comment.IndexOf(mark, StringComparison.Ordinal), Is.EqualTo(comment.Length - mark.Length));
            else
                Assert.That(comment.Split('\n'), Is.All.StartsWith(mark));
        }
    }

    [Test]
    public void ATitleCannotBreakOutOfItsLink()
    {
        IList<Source> sources = [new("A [strange] title\\with a break\nin it", "https://example.org/", SourceOrigin.TOOL)];

        Assert.That(EntriesOf(sources.ToMarkdown()).Single(), Is.EqualTo(@"- [1] [A \[strange\] title\\with a break in it](<https://example.org/>)"), "Brackets and backslashes are escaped, and the line break becomes a space so the entry stays one line.");
    }

    [Test]
    public void ALocalPathKeepsWorkingAsALink()
    {
        // This is what a RAG hit on a file of the user looks like, and spaces in file names are the
        // rule rather than the exception:
        IList<Source> sources = [new("Handbook (page 12)", "file:///Users/someone/My Documents/handbook.pdf", SourceOrigin.RAG)];

        Assert.That(EntriesOf(sources.ToMarkdown()).Single(), Is.EqualTo("- [1] [Handbook (page 12)](<file:///Users/someone/My%20Documents/handbook.pdf>)"), "A space would end the link destination, so it is escaped.");
    }

    [Test]
    public void NoSourcesMeanNoText()
    {
        IList<Source> sources = [];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sources.ToMarkdown(), Is.Empty);
            Assert.That(sources.ToExportMarkdown(), Is.Empty, "An answer nobody had to look up gets no heading over an empty list.");
        }
    }

    [Test]
    public void TheExportPutsOneHeadingOfItsOwnAboveTheGroups()
    {
        IList<Source> sources =
        [
            new("Search result", "https://example.org/search", SourceOrigin.TOOL),
            new("Handbook", "https://example.org/handbook", SourceOrigin.RAG),
        ];

        var exported = sources.ToExportMarkdown();
        var document = Markdig.Markdown.Parse(exported, Markdown.SAFE_MARKDOWN_PIPELINE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(document.OfType<HeadingBlock>().Select(heading => heading.Level), Is.EqualTo(new[] { 1, 2, 2 }), "One heading of its own stands above the two groups the chat already shows.");
            Assert.That(exported, Does.EndWith(sources.ToMarkdown()), "Below that heading, the export is what the chat shows, unchanged.");
        }
    }

    [Test]
    public void TheGroupingIsWhatTheChatAndTheExportBothRead()
    {
        // Mixed on purpose, and with two sources of one origin, so neither the order of the groups
        // nor the order inside a group can come from the order of the input:
        IList<Source> sources =
        [
            new("Handbook", "https://example.org/handbook", SourceOrigin.RAG),
            new("Search result", "https://example.org/search", SourceOrigin.TOOL),
            new("Cited by the model", "https://example.org/cited", SourceOrigin.LLM),
            new("Second handbook", "https://example.org/handbook-2", SourceOrigin.RAG),
        ];

        var listed = sources.GroupSources().SelectMany(group => group.Sources).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sources.GroupSources(), Has.Count.EqualTo(3), "Each of the three origins has a source, so each of them is a group.");
            Assert.That(listed.Select(numbered => numbered.Source.Title), Is.EqualTo(new[] { "Cited by the model", "Search result", "Handbook", "Second handbook" }), "What the AI cited comes first, then what the tools read, then what the data providers gave.");
            Assert.That(listed.Select(numbered => numbered.Number), Is.EqualTo(new[] { 1, 2, 3, 4 }), "The number runs through the whole list instead of starting over per group.");
        }
    }

    [Test]
    public void AnOriginWithoutSourcesIsNoGroup()
    {
        IList<Source> sources = [new("Search result", "https://example.org/search", SourceOrigin.TOOL)];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sources.GroupSources().Select(group => group.Sources.Count), Is.EqualTo(new[] { 1 }), "An answer which only used a tool gets one group, not three with two of them empty.");
            Assert.That(new List<Source>().GroupSources(), Is.Empty, "An answer nobody had to look up gets no group at all.");
        }
    }

    [Test]
    public void TheMarkdownListsExactlyWhatTheGroupingSaysItShould()
    {
        IList<Source> sources =
        [
            new("Handbook (Page 12)", "file:///Users/someone/handbook.pdf#page=12", SourceOrigin.RAG),
            new("Cited by the model", "https://example.org/cited", SourceOrigin.LLM),
        ];

        var entries = EntriesOf(sources.ToMarkdown());
        var listed = sources.GroupSources().SelectMany(group => group.Sources).ToList();

        Assert.That(entries, Has.Count.EqualTo(listed.Count), "Every source the grouping lists is written out, and nothing else is.");
        for (var index = 0; index < entries.Count; index++)
            Assert.That(entries[index], Does.StartWith($"- [{listed[index].Number}] ").And.Contains(listed[index].Source.Title), "The Markdown and the chat read the same grouping, so a source cannot be numbered one way here and another way there.");
    }

    [Test]
    public void AReaderWhichCannotFollowAPageGetsTheDocumentWithoutOne()
    {
        IList<Source> sources =
        [
            new("Handbook (Page 266)", "file:///Users/someone/My Documents/handbook.pdf#page=266", SourceOrigin.RAG),
            new("An older answer", "file:///Users/someone/handbook.pdf#chunk=3", SourceOrigin.RAG),
            new("A section of an article", "https://example.org/article#results", SourceOrigin.LLM),
        ];

        Assert.That(EntriesOf(sources.ToMarkdown(keepPageAnchors: false)), Is.EqualTo(new[]
        {
            "- [1] [A section of an article](<https://example.org/article#results>)",
            "- [2] [Handbook (Page 266)](<file:///Users/someone/My%20Documents/handbook.pdf>)",
            "- [3] [An older answer](<file:///Users/someone/handbook.pdf>)",
        }), "Word and LibreOffice take the fragment of a local link for part of the file name and refuse the link, so the local links lose it -- and the web link keeps its own, where a fragment names a section of the page and belongs to the address.");
    }

    [Test]
    public void AReaderWhichFollowsAPageIsToldIt()
    {
        IList<Source> sources = [new("Handbook (Page 266)", "file:///Users/someone/handbook.pdf#page=266", SourceOrigin.RAG)];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(EntriesOf(sources.ToMarkdown()).Single(), Does.EndWith("handbook.pdf#page=266>)"), "A browser and a PDF reader open the document where the passage is, so they are told the page.");
            Assert.That(EntriesOf(sources.ToExportMarkdown()).Single(), Does.EndWith("handbook.pdf#page=266>)"), "The clipboard and every text format keep it as well; only the two office formats ask for it to be dropped.");
        }
    }

    [Test]
    public void AKnownPageRidesInTheLinkOfASource()
    {
        var location = LocationOf("file:///Users/someone/My%20Documents/Gr%C3%B6%C3%9Fere%20%C3%9Cbersicht.pdf#page=12");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(location.Path, Does.EndWith("Größere Übersicht.pdf").And.Contains("My Documents"), "The percent-encoding of the link is undone, so the program is handed the name the file really has.");
            Assert.That(location.PageNumber, Is.EqualTo(12), "This is the page the passage was found on, and the page the document is opened at.");
        }
    }

    [Test]
    public void APathOfAWindowsMachineComesBackAsOne()
    {
        var location = LocationOf("file:///C:/Users/someone/Documents/handbook.pdf#page=3");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(location.Path, Is.EqualTo(@"C:\Users\someone\Documents\handbook.pdf"), "A drive letter and backslashes are what a program on Windows is handed -- and what the link was made from there.");
            Assert.That(location.PageNumber, Is.EqualTo(3));
        }
    }

    [Test]
    public void AChatFromBeforeThisReleaseKeepsItsDocumentAndLosesOnlyItsPage()
    {
        var location = LocationOf("file:///Users/someone/handbook.pdf#chunk=3");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(location.Path, Does.EndWith("handbook.pdf"), "Such a source still names its document, so the click still opens it.");
            Assert.That(location.PageNumber, Is.Null, "A chunk is not a page: no program can be sent to one, so the document opens on its first page.");
        }
    }

    [Test]
    public void ALinkWithoutAFragmentNamesNoPage()
    {
        Assert.That(LocationOf("file:///Users/someone/handbook.pdf").PageNumber, Is.Null);
    }

    [Test]
    public void APageWhichIsNoPageIsReadAsNone()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(LocationOf("file:///Users/someone/handbook.pdf#page=0").PageNumber, Is.Null, "Pages are counted from one, so a zero is not a page.");
            Assert.That(LocationOf("file:///Users/someone/handbook.pdf#page=-2").PageNumber, Is.Null);
            Assert.That(LocationOf("file:///Users/someone/handbook.pdf#page=twelve").PageNumber, Is.Null);
            Assert.That(LocationOf("file:///Users/someone/handbook.pdf#chunk=3&page=12").PageNumber, Is.EqualTo(12), "A link which already carried a fragment gets the page appended with an ampersand, and it is found there too.");
        }
    }

    [TestCase("Angebot #2.pdf")]
    [TestCase("100%41 Rabatt.pdf")]
    [TestCase("Frage?.txt")]
    [TestCase("Bericht ä ß € é ø ş ł ж 日本 한.pdf")]
    [TestCase("Ma\u0308rz.pdf")]
    public void AFileKeepsItsWholePathOnTheWayThroughItsAddress(string name)
    {
        // What the address escapes must come back as it was, or the list of sources opens another file, or none:
        var path = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "Ordner mit Leerzeichen", name));
        ISource source = new Source(name, SourceExtensions.CreateFileSourceUrl(path), SourceOrigin.TOOL);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(source.TryGetDocumentLocation(out var location), Is.True);
            Assert.That(location.Path, Is.EqualTo(path), "Neither # nor ? may end the path, and % names no escaped character.");
            Assert.That(location.PageNumber, Is.Null);
        }
    }

    [Test]
    public void AWebSourceNamesNoDocumentAtAll()
    {
        // The fragment reads like a page on purpose: what decides is the scheme, not the fragment.
        ISource source = new Source("Article", "https://example.org/article#page=12", SourceOrigin.LLM);

        Assert.That(source.TryGetDocumentLocation(out _), Is.False, "A web source is opened by the browser and has no path to hand to a program.");
    }

    [Test]
    public void AMailIsToldApartByTheAddressItsToolGaveIt()
    {
        ISource mail = new Source("Mail: Budget — Alice, 2026-09-10", SourceExtensions.CreateMailSourceUrl("9e4b2c7a-1d3f-4a8e-b6c5-2f0d7e1b3a64", "5e2a9c1f-7b3d-4f8e-a6c4-1d9b0e7f3a52"), SourceOrigin.TOOL);
        ISource webPage = new Source("Article", "https://example.org/mailbox/article", SourceOrigin.TOOL);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mail.IsMailSource(), Is.True);
            Assert.That(mail.TryGetDocumentLocation(out _), Is.False, "A mail is no file a program could open.");
            Assert.That(webPage.IsMailSource(), Is.False, "What decides is the scheme, not a word somewhere in the address.");
            Assert.That(webPage.TryGetMailLocation(out _), Is.False);
        }
    }

    /// <remarks>
    /// An organization may write the id of a mailbox in upper case.
    /// </remarks>
    [TestCase("9e4b2c7a-1d3f-4a8e-b6c5-2f0d7e1b3a64")]
    [TestCase("9E4B2C7A-1D3F-4A8E-B6C5-2F0D7E1B3A64")]
    public void TheAddressOfAMailLeadsBackToIt(string mailboxId)
    {
        ISource mail = new Source("Mail: Übersicht 日本 — Alice, 2026-09-10", SourceExtensions.CreateMailSourceUrl(mailboxId, "5e2a9c1f-7b3d-4f8e-a6c4-1d9b0e7f3a52"), SourceOrigin.TOOL);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mail.TryGetMailLocation(out var location), Is.True);
            Assert.That(location, Is.EqualTo(new SourceMailLocation(mailboxId, "5e2a9c1f-7b3d-4f8e-a6c4-1d9b0e7f3a52")));
        }
    }

    [TestCase("")]
    [TestCase("mailbox://")]
    [TestCase("mailbox://9e4b2c7a")]
    [TestCase("mailbox:///5e2a9c1f")]
    [TestCase("mailbox://9e4b2c7a/")]
    [TestCase("mailbox://9e4b2c7a/5e2a9c1f/more")]
    [TestCase("mailto:alice@example.org")]
    public void AnIncompleteAddressNamesNoMail(string address) => Assert.That(SourceExtensions.TryReadMailSourceUrl(address, out _), Is.False);

    [Test]
    public void WhatOnlyADataSourceKnowsIsNamedWithoutALink()
    {
        IList<Source> sources = [new("handbook.pdf", SourceExtensions.CreateRetrievalSourceUrl("handbook.pdf", "docs/handbook.pdf"), SourceOrigin.RAG)];

        var entries = EntriesOf(sources.ToMarkdown());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sources[0].HasNoLink(), Is.True);
            Assert.That(sources[0].IsMailSource(), Is.False);
            Assert.That(entries[0], Is.EqualTo("- [1] handbook.pdf"), "Exported or copied, an address only AI Studio understands would be a link nobody can follow.");
        }
    }

    [Test]
    public void AMailIsNamedWithoutALinkThatLeadsNowhere()
    {
        IList<Source> sources =
        [
            new("Mail: Budget [draft] — Alice, 2026-09-10", SourceExtensions.CreateMailSourceUrl("9e4b2c7a-1d3f-4a8e-b6c5-2f0d7e1b3a64", "5e2a9c1f-7b3d-4f8e-a6c4-1d9b0e7f3a52"), SourceOrigin.TOOL),
            new("Search result", "https://example.org/search", SourceOrigin.TOOL),
        ];

        var entries = EntriesOf(sources.ToMarkdown());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entries[0], Is.EqualTo(@"- [1] Mail: Budget \[draft\] — Alice, 2026-09-10"), "Exported or copied, a mailbox address would be a link nobody can follow.");
            Assert.That(entries[1], Is.EqualTo("- [2] [Search result](<https://example.org/search>)"), "Every other source keeps its link.");
        }
    }

    /// <summary>
    /// Reads where the link of a source points, and fails the test when it points nowhere.
    /// </summary>
    /// <param name="url">The link of the source.</param>
    /// <returns>The document and the page the link names.</returns>
    private static SourceDocumentLocation LocationOf(string url)
    {
        ISource source = new Source("Handbook", url, SourceOrigin.RAG);

        Assert.That(source.TryGetDocumentLocation(out var location), Is.True, "This link names a file, so a location is what it has.");
        return location;
    }

    /// <summary>
    /// Reads the entries of a source list, without the headings above them.
    /// </summary>
    /// <param name="markdown">The Markdown of the sources.</param>
    /// <returns>The entries, in the order they stand in.</returns>
    private static IReadOnlyList<string> EntriesOf(string markdown) => markdown
        .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Where(line => line.StartsWith("- [", StringComparison.Ordinal))
        .ToList();
}