using AIStudio.Tools.DocumentSegments;
using AIStudio.Tools.DocumentSegments.Word;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

using Microsoft.Extensions.Logging.Abstractions;

using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using V = DocumentFormat.OpenXml.Vml;
using W = DocumentFormat.OpenXml.Wordprocessing;
using Wps = DocumentFormat.OpenXml.Office2010.Word.DrawingShape;

using static AIStudio.Tests.Tools.DocumentSegments.Word.TestWordDocument;

namespace AIStudio.Tests.Tools.DocumentSegments.Word;

/// <summary>
/// Checks which parts of a Word document a model works on, and that everything else stays as it is.
/// </summary>
[TestFixture]
public sealed class WordSegmentFormatTests
{
    private const string LINK_PARAGRAPH = "Read the <1>manual</1> first.<2/>Done";

    private readonly WordSegmentFormat format = new();
    private string testFolder = string.Empty;
    private string source = string.Empty;
    private string target = string.Empty;

    [SetUp]
    public void CreateDocument()
    {
        this.testFolder = Directory.CreateDirectory(Path.Join(Path.GetTempPath(), "mindwork-ai-studio-tests", Guid.NewGuid().ToString("N"))).FullName;
        this.source = Path.Join(this.testFolder, "source.docx");
        this.target = Path.Join(this.testFolder, "target.docx");
        TestWordDocument.CreateSample(this.source);
    }

    [TearDown]
    public void RemoveFolder() => Directory.Delete(this.testFolder, true);

    [Test]
    public async Task TheParagraphsBecomeSegmentsWithTags()
    {
        var keys = (await this.format.ReadAsync(this.source, NullLogger.Instance, CancellationToken.None)).Select(segment => segment.Key).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(keys, Does.Contain("Getting started"));
            Assert.That(keys, Does.Contain(LINK_PARAGRAPH), "A link is a pair, a tab a tag of its own.");
            Assert.That(keys, Does.Contain("See the note<1/>"), "The reference to a footnote is a tag of its own.");
            Assert.That(keys, Does.Contain("<1>Introduction</1>"), "The result of a field is words within a pair.");
            Assert.That(keys, Does.Contain("<1>Chapter</1>"), "A bookmark around words is a pair, so that a cross reference to it shows the new words alone.");
            Assert.That(keys, Does.Contain("Mixed <1>bold</1> words"), "A word in bold is a pair.");
            Assert.That(keys, Does.Contain("Confidential"), "Headers are read.");
            Assert.That(keys, Does.Contain("Page footer"), "Footers are read.");
            Assert.That(keys, Does.Contain("<1/> A note."), "Footnotes are read, without their separators.");
            Assert.That(keys, Does.Contain("<1/> An endnote."), "Endnotes are read, without their separators.");
        }
    }

    [Test]
    public async Task WritingTheSourceBackChangesNothing()
    {
        var result = await this.format.WriteAsync(this.source, this.target, await this.ResultsAsync(key => key), "de-DE", NullLogger.Instance, CancellationToken.None);

        using var sourceDocument = WordprocessingDocument.Open(this.source, false);
        using var targetDocument = WordprocessingDocument.Open(this.target, false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(SegmentWriteOutcome.WRITTEN));
            Assert.That(BodyOf(targetDocument).OuterXml, Is.EqualTo(BodyOf(sourceDocument).OuterXml));
        }
    }

    [Test]
    public async Task NewWordsKeepTheStructure()
    {
        var result = await this.format.WriteAsync(this.source, this.target, await this.ResultsAsync(key => key.ToUpperInvariant()), "de-DE", NullLogger.Instance, CancellationToken.None);

        using var sourceDocument = WordprocessingDocument.Open(this.source, false);
        using var document = WordprocessingDocument.Open(this.target, false);
        var paragraphs = BodyOf(document).Elements<W.Paragraph>().ToList();
        var link = paragraphs[1].Descendants<W.Hyperlink>().SingleOrDefault();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(TestWordDocument.ValidationErrorsOf(document), Is.EqualTo(TestWordDocument.ValidationErrorsOf(sourceDocument)), "The new document is as valid as the source.");
            Assert.That(result.SimplifiedCount, Is.Zero, "Every paragraph keeps its inline structure and formatting.");

            Assert.That(paragraphs[0].InnerText, Is.EqualTo("GETTING STARTED"));
            Assert.That(link?.InnerText, Is.EqualTo("MANUAL"), "The link encloses its new words.");
            Assert.That(link?.Id?.Value, Is.EqualTo("rIdManual"), "The link keeps its address.");
            Assert.That(paragraphs[1].Descendants<W.TabChar>().Count(), Is.EqualTo(1), "The tab stays.");
            Assert.That(paragraphs[1].InnerText, Is.EqualTo("READ THE MANUAL FIRST.DONE"));

            Assert.That(paragraphs[2].Descendants<W.FootnoteReference>().Select(reference => reference.Id?.Value), Is.EqualTo(new long?[] { 1 }), "The reference to the footnote stays.");

            Assert.That(paragraphs[3].Descendants<W.FieldChar>().Select(fieldChar => fieldChar.FieldCharType?.Value), Is.EqualTo(new[] { W.FieldCharValues.Begin, W.FieldCharValues.Separate, W.FieldCharValues.End }), "The field keeps its parts in their order.");
            Assert.That(paragraphs[3].Descendants<W.Text>().Select(text => text.Text), Is.EqualTo(new[] { "INTRODUCTION" }), "The new words are the result of the field.");
            Assert.That(paragraphs[3].Descendants<W.FieldCode>().Single().Text, Is.EqualTo(" REF _Ref1 \\h "), "The instruction of the field stays.");

            Assert.That(paragraphs[4].ChildElements.First(), Is.TypeOf<W.BookmarkStart>(), "The bookmark starts before the new words.");
            Assert.That(paragraphs[4].ChildElements.Last(), Is.TypeOf<W.BookmarkEnd>(), "The bookmark ends after the new words.");
            Assert.That(paragraphs[4].InnerText, Is.EqualTo("CHAPTER"));

            Assert.That(paragraphs[5].InnerText, Is.EqualTo("MIXED BOLD WORDS"));
            Assert.That(paragraphs[5].Elements<W.Run>().Where(run => run.RunProperties?.Bold is not null).Select(run => run.InnerText), Is.EqualTo(new[] { "BOLD" }), "The word in bold stays bold.");
            Assert.That(paragraphs[6].InnerText, Is.EqualTo("2026"));

            Assert.That(document.MainDocumentPart!.HeaderParts.Single().Header!.InnerText, Is.EqualTo("CONFIDENTIAL"));
            Assert.That(document.MainDocumentPart.FooterParts.Single().Footer!.InnerText, Is.EqualTo("PAGE FOOTER"));
            Assert.That(document.MainDocumentPart.FootnotesPart!.Footnotes!.Elements<W.Footnote>().Last().InnerText, Is.EqualTo(" A NOTE."));
            Assert.That(document.MainDocumentPart.EndnotesPart!.Endnotes!.Elements<W.Endnote>().Last().InnerText, Is.EqualTo(" AN ENDNOTE."));
            Assert.That(link?.Descendants<W.Languages>().SingleOrDefault()?.Val?.Value, Is.EqualTo("de-DE"), "New words carry their language.");
        }
    }

    [Test]
    public async Task WhatTheModelDroppedFollowsItsWords()
    {
        var results = await this.ResultsAsync(key => key == LINK_PARAGRAPH ? "Lies zuerst das Handbuch. Fertig" : key);

        var result = await this.format.WriteAsync(this.source, this.target, results, "de-DE", NullLogger.Instance, CancellationToken.None);

        using var document = WordprocessingDocument.Open(this.target, false);
        var paragraph = BodyOf(document).Elements<W.Paragraph>().ElementAt(1);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.SimplifiedCount, Is.EqualTo(1));
            Assert.That(paragraph.InnerText, Is.EqualTo("Lies zuerst das Handbuch. Fertig"));
            Assert.That(paragraph.Descendants<W.Hyperlink>(), Is.Empty, "A link whose tags the model dropped goes.");
            Assert.That(paragraph.Elements<W.Run>().Last().GetFirstChild<W.TabChar>(), Is.Not.Null, "The tab follows the words rather than getting lost.");
        }
    }

    /// <remarks>
    /// The format skips a paragraph whose text stays as it was, so this test hands every key to the writer itself:
    /// a writer which puts a paragraph together again from its own tags has to yield the same document.
    /// </remarks>
    [Test]
    public void WritingEveryKeyThroughTheWriterKeepsTheDocument()
    {
        File.Copy(this.source, this.target);
        using (var document = WordprocessingDocument.Open(this.target, true))
        {
            foreach (var paragraph in WordSegmentReader.Read(document))
                Assert.That(WordParagraphWriter.Write(paragraph, new(paragraph.Segment.Key, paragraph.Segment.Source, IsTransformed: true), string.Empty), Is.True, $"'{paragraph.Segment.Key}' keeps its inline structure and formatting.");
        }

        using var sourceDocument = WordprocessingDocument.Open(this.source, false);
        using var targetDocument = WordprocessingDocument.Open(this.target, false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(targetDocument), Is.EqualTo(ValidationErrorsOf(sourceDocument)), "The new document is as valid as the source.");
            foreach (var (sourceRoot, targetRoot) in RootsOf(sourceDocument).Zip(RootsOf(targetDocument)))
            {
                Assert.That(StructureOf(targetRoot), Is.EqualTo(StructureOf(sourceRoot)), $"Every element of {sourceRoot.LocalName} besides the runs stays, in its order.");
                Assert.That(FormattedTextOf(targetRoot), Is.EqualTo(FormattedTextOf(sourceRoot)), $"Every word of {sourceRoot.LocalName} keeps its formatting.");
            }
        }
    }

    [Test]
    public async Task ATextBoxKeepsTheNewWordsOfItsParagraphs()
    {
        this.CreateWithTextBox();

        var result = await this.format.WriteAsync(this.source, this.target, await this.ResultsAsync(key => key.ToUpperInvariant()), string.Empty, NullLogger.Instance, CancellationToken.None);

        Assert.That(result.SimplifiedCount, Is.Zero);
        this.AssertTextBoxIsWritten();
    }

    [Test]
    public void ATextBoxKeepsTheNewWordsOfItsParagraphsInEitherOrder()
    {
        this.CreateWithTextBox();
        File.Copy(this.source, this.target);

        // The format writes the paragraph around the text box first; here, the paragraphs within the text box come first:
        using (var document = WordprocessingDocument.Open(this.target, true))
        {
            foreach (var paragraph in WordSegmentReader.Read(document).Reverse())
                WordParagraphWriter.Write(paragraph, new(paragraph.Segment.Key.ToUpperInvariant(), paragraph.Segment.Source, IsTransformed: true), string.Empty);
        }

        this.AssertTextBoxIsWritten();
    }

    [Test]
    public async Task OnlyContentControlsWithWordsOfTheUserAreRead()
    {
        var editable = new W.SdtRun(new W.SdtProperties(new W.SdtAlias { Val = "Name" }), new W.SdtContentRun(Run("Alice")));
        var choice = new W.SdtRun(new W.SdtProperties(new W.SdtContentDropDownList(new W.ListItem { DisplayText = "Yes", Value = "Yes" })), new W.SdtContentRun(Run("Yes")));
        var bound = new W.SdtBlock(
            new W.SdtProperties(new W.DataBinding { XPath = "/data/name", StoreItemId = "{6A55B0DB-1A2F-4D0E-9B3A-1F0C3D3B2E11}" }),
            new W.SdtContentBlock(Paragraph(Run("Bound text"))));
        Create(this.source, Paragraph(Run("Name: "), editable, Run(" Choice: "), choice));
        using (var sourceToExtend = WordprocessingDocument.Open(this.source, true))
            BodyOf(sourceToExtend).AppendChild(bound);

        var keys = (await this.format.ReadAsync(this.source, NullLogger.Instance, CancellationToken.None)).Select(segment => segment.Key).ToList();
        await this.format.WriteAsync(this.source, this.target, await this.ResultsAsync(key => key.ToUpperInvariant()), string.Empty, NullLogger.Instance, CancellationToken.None);

        using var sourceDocument = WordprocessingDocument.Open(this.source, false);
        using var document = WordprocessingDocument.Open(this.target, false);
        var contentControls = BodyOf(document).Descendants<W.SdtRun>().ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(keys, Is.EqualTo(new[] { "Name: <1>Alice</1> Choice: <2/>" }), "Words of the user are a pair, a choice is a tag of its own, and bound words stay out.");
            Assert.That(ValidationErrorsOf(document), Is.EqualTo(ValidationErrorsOf(sourceDocument)), "The new document is as valid as the source.");
            Assert.That(contentControls.Select(contentControl => contentControl.InnerText), Is.EqualTo(new[] { "ALICE", "Yes" }));
            Assert.That(BodyOf(document).Descendants<W.SdtBlock>().Single().InnerText, Is.EqualTo("Bound text"));
        }
    }

    [Test]
    public async Task ADeletionOfTheChangeTrackingStaysAsItIs()
    {
        Create(this.source, Paragraph(
            Run("Keep "),
            new W.DeletedRun(new W.Run(new W.DeletedText("gone"))) { Id = "1", Author = "Tester" },
            new W.InsertedRun(Run("new")) { Id = "2", Author = "Tester" }));

        var keys = (await this.format.ReadAsync(this.source, NullLogger.Instance, CancellationToken.None)).Select(segment => segment.Key).ToList();
        await this.format.WriteAsync(this.source, this.target, await this.ResultsAsync(key => key.ToUpperInvariant()), string.Empty, NullLogger.Instance, CancellationToken.None);

        using var sourceDocument = WordprocessingDocument.Open(this.source, false);
        using var document = WordprocessingDocument.Open(this.target, false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(keys, Is.EqualTo(new[] { "Keep <1/><2>new</2>" }), "Deleted words are no words of the paragraph any more.");
            Assert.That(ValidationErrorsOf(document), Is.EqualTo(ValidationErrorsOf(sourceDocument)), "The new document is as valid as the source.");
            Assert.That(BodyOf(document).Descendants<W.DeletedRun>().Single().InnerText, Is.EqualTo("gone"));
            Assert.That(BodyOf(document).Descendants<W.InsertedRun>().Single().InnerText, Is.EqualTo("NEW"));
        }
    }

    [Test]
    public async Task AFieldAcrossParagraphsKeepsItsParts()
    {
        // A table of contents starts in one paragraph and ends in another one:
        Create(this.source,
            Paragraph(
                new W.Run(new W.FieldChar { FieldCharType = W.FieldCharValues.Begin }),
                new W.Run(new W.FieldCode(" TOC \\o \"1-3\" ") { Space = SpaceProcessingModeValues.Preserve }),
                new W.Run(new W.FieldChar { FieldCharType = W.FieldCharValues.Separate }),
                Run("Introduction")),
            Paragraph(Run("Methods"), new W.Run(new W.FieldChar { FieldCharType = W.FieldCharValues.End })));

        var keys = (await this.format.ReadAsync(this.source, NullLogger.Instance, CancellationToken.None)).Select(segment => segment.Key).ToList();
        await this.format.WriteAsync(this.source, this.target, await this.ResultsAsync(key => key.ToUpperInvariant()), string.Empty, NullLogger.Instance, CancellationToken.None);

        using var sourceDocument = WordprocessingDocument.Open(this.source, false);
        using var document = WordprocessingDocument.Open(this.target, false);
        var paragraphs = BodyOf(document).Elements<W.Paragraph>().ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(keys, Is.EqualTo(new[] { "Introduction", "Methods" }), "The parts of a field which goes on in another paragraph are no tags, so the model cannot move them among the words.");
            Assert.That(ValidationErrorsOf(document), Is.EqualTo(ValidationErrorsOf(sourceDocument)), "The new document is as valid as the source.");
            Assert.That(BodyOf(document).Descendants<W.FieldChar>().Select(fieldChar => fieldChar.FieldCharType?.Value), Is.EqualTo(new[] { W.FieldCharValues.Begin, W.FieldCharValues.Separate, W.FieldCharValues.End }));
            Assert.That(BodyOf(document).InnerText, Is.EqualTo(" TOC \\o \"1-3\" INTRODUCTIONMETHODS"));
            Assert.That(paragraphs[0].Elements<W.Run>().First().GetFirstChild<W.FieldChar>()?.FieldCharType?.Value, Is.EqualTo(W.FieldCharValues.Begin), "The start stays at the start of its paragraph.");
            Assert.That(paragraphs[1].Elements<W.Run>().Last().GetFirstChild<W.FieldChar>()?.FieldCharType?.Value, Is.EqualTo(W.FieldCharValues.End), "The end stays at the end of its paragraph.");
        }
    }

    [Test]
    public async Task WordsBesideAFieldAcrossParagraphsLeaveTheFieldRatherThanJoinIt()
    {
        // A field which starts after words and ends before words; an update of the field replaces its result:
        Create(this.source,
            Paragraph(
                Run("Contents: "),
                new W.Run(new W.FieldChar { FieldCharType = W.FieldCharValues.Begin }),
                new W.Run(new W.FieldCode(" TOC \\o \"1-3\" ") { Space = SpaceProcessingModeValues.Preserve }),
                new W.Run(new W.FieldChar { FieldCharType = W.FieldCharValues.Separate }),
                Run("Introduction")),
            Paragraph(Run("Methods"), new W.Run(new W.FieldChar { FieldCharType = W.FieldCharValues.End }), Run(" Chapter 1")));

        await this.format.WriteAsync(this.source, this.target, await this.ResultsAsync(key => key.ToUpperInvariant()), string.Empty, NullLogger.Instance, CancellationToken.None);

        using var document = WordprocessingDocument.Open(this.target, false);
        var paragraphs = BodyOf(document).Elements<W.Paragraph>().ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(paragraphs[0].Elements<W.Run>().First().InnerText, Is.EqualTo("CONTENTS: INTRODUCTION"), "The words come first, so an update never deletes them.");
            Assert.That(paragraphs[0].Elements<W.Run>().Last().GetFirstChild<W.FieldChar>()?.FieldCharType?.Value, Is.EqualTo(W.FieldCharValues.Separate));
            Assert.That(paragraphs[1].Elements<W.Run>().First().GetFirstChild<W.FieldChar>()?.FieldCharType?.Value, Is.EqualTo(W.FieldCharValues.End), "The words follow the end, so an update never deletes them.");
            Assert.That(paragraphs[1].InnerText, Is.EqualTo("METHODS CHAPTER 1"));
        }
    }

    [Test]
    public async Task WordsWhoseTagsCannotBeReadKeepEverythingTheTagsStoodFor()
    {
        var results = await this.ResultsAsync(key => key == LINK_PARAGRAPH ? "Lies zuerst das <1>Handbuch. Fertig" : key);

        var result = await this.format.WriteAsync(this.source, this.target, results, "de-DE", NullLogger.Instance, CancellationToken.None);

        using var document = WordprocessingDocument.Open(this.target, false);
        var paragraph = BodyOf(document).Elements<W.Paragraph>().ElementAt(1);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.SimplifiedCount, Is.EqualTo(1));
            Assert.That(paragraph.InnerText, Is.EqualTo("Lies zuerst das Handbuch. Fertig"), "The words stay, without tags.");
            Assert.That(paragraph.Elements<W.Run>().Last().GetFirstChild<W.TabChar>(), Is.Not.Null, "The tab follows the words rather than getting lost.");
        }
    }

    [Test]
    public async Task AChangedSourceWritesNothing()
    {
        var result = await this.format.WriteAsync(this.source, this.target, new SegmentResults(new Dictionary<string, SegmentOutcome>()), "de-DE", NullLogger.Instance, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(SegmentWriteOutcome.SOURCE_CHANGED));
            Assert.That(File.Exists(this.target), Is.False);
        }
    }

    private async Task<SegmentResults> ResultsAsync(Func<string, string> transform)
    {
        var segments = await this.format.ReadAsync(this.source, NullLogger.Instance, CancellationToken.None);
        return new SegmentResults(segments
            .Where(segment => segment.HasWords)
            .DistinctBy(segment => segment.Key)
            .ToDictionary(segment => segment.Key, segment => SegmentOutcome.Transformed(transform(segment.Key))));
    }

    private static W.Body BodyOf(WordprocessingDocument document) => document.MainDocumentPart!.Document!.Body!;

    private void AssertTextBoxIsWritten()
    {
        using var sourceDocument = WordprocessingDocument.Open(this.source, false);
        using var document = WordprocessingDocument.Open(this.target, false);
        var paragraph = BodyOf(document).Elements<W.Paragraph>().Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(document), Is.EqualTo(ValidationErrorsOf(sourceDocument)), "The new document is as valid as the source.");
            Assert.That(string.Concat(paragraph.Elements<W.Run>().SelectMany(run => run.Elements<W.Text>()).Select(text => text.Text)), Is.EqualTo("BEFORE  AFTER"));
            Assert.That(paragraph.Descendants<W.TextBoxContent>().Select(content => content.InnerText), Is.EqualTo(new[] { "INSIDE THE BOX", "INSIDE THE BOX" }), "Both copies of the text box keep their new words, which only moving the text box keeps.");
        }
    }

    /// <summary>
    /// A document with a text box, which declares the prefix of the shapes of current versions of Word at its root, as Word does.
    /// </summary>
    private void CreateWithTextBox()
    {
        Create(this.source, ParagraphWithTextBox());
        using var document = WordprocessingDocument.Open(this.source, true);
        document.MainDocumentPart!.Document!.AddNamespaceDeclaration("wps", "http://schemas.microsoft.com/office/word/2010/wordprocessingShape");
    }

    /// <summary>
    /// A paragraph with a text box, as Word writes it: one copy for current versions of Word, one for older ones.
    /// </summary>
    private static W.Paragraph ParagraphWithTextBox()
    {
        var textBox = new AlternateContent(
            new AlternateContentChoice(new W.Drawing(new DW.Inline(
                new DW.Extent { Cx = 914_400, Cy = 457_200 },
                new DW.DocProperties { Id = 1U, Name = "Text Box 1" },
                new A.Graphic(new A.GraphicData(new Wps.WordprocessingShape(
                    new Wps.NonVisualDrawingShapeProperties { TextBox = true },
                    new Wps.ShapeProperties(),
                    new Wps.TextBoxInfo2(new W.TextBoxContent(Paragraph(Run("Inside the box")))),
                    new Wps.TextBodyProperties())) { Uri = "http://schemas.microsoft.com/office/word/2010/wordprocessingShape" })))) { Requires = "wps" },
            new AlternateContentFallback(new W.Picture(new V.Shape(new V.TextBox(new W.TextBoxContent(Paragraph(Run("Inside the box"))))) { Id = "Text Box 1" })));

        return Paragraph(Run("Before "), new W.Run(textBox), Run(" after"));
    }

    private static IEnumerable<OpenXmlElement> RootsOf(WordprocessingDocument document)
    {
        var mainPart = document.MainDocumentPart!;
        yield return mainPart.Document!.Body!;
        yield return mainPart.HeaderParts.Single().Header!;
        yield return mainPart.FooterParts.Single().Footer!;
        yield return mainPart.FootnotesPart!.Footnotes!;
        yield return mainPart.EndnotesPart!.Endnotes!;
    }

    /// <summary>
    /// The elements of a part in their order, apart from runs and their properties, which a writer may split or join.
    /// </summary>
    private static List<string> StructureOf(OpenXmlElement root) => root
        .Descendants()
        .Where(element => element is not (W.Run or W.Text or W.RunProperties) && !element.Ancestors<W.RunProperties>().Any())
        .Select(element => element.LocalName)
        .ToList();

    /// <summary>
    /// The words of a part with their formatting, joined where the formatting stays the same.
    /// </summary>
    private static List<string> FormattedTextOf(OpenXmlElement root)
    {
        var spans = new List<(string Format, string Text)>();
        foreach (var text in root.Descendants<W.Text>())
        {
            var format = text.Ancestors<W.Run>().FirstOrDefault()?.RunProperties?.OuterXml ?? string.Empty;
            if (spans.Count > 0 && spans[^1].Format == format)
                spans[^1] = (format, spans[^1].Text + text.Text);
            else
                spans.Add((format, text.Text));
        }

        return spans.Select(span => $"{span.Format}: {span.Text}").ToList();
    }
}