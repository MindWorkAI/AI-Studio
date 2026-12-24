using System.Globalization;

using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.Word;
using AIStudio.Tools;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.DocumentWriting;
using AIStudio.Tools.Services;
using AIStudio.Tools.Word;

using DocumentFormat.OpenXml.Packaging;

using Microsoft.Extensions.Logging.Abstractions;

using W = DocumentFormat.OpenXml.Wordprocessing;

using static AIStudio.Tests.Tools.Word.TestWordFormTemplate;

namespace AIStudio.Tests.Tools.DocumentWriting;

/// <summary>
/// Checks how a document comes about without a dialog or a message: what it holds, and what the writer reports about it.
/// </summary>
/// <remarks>
/// The computer of these tests has no Pandoc, so they say the same on the servers of the pipeline as on any other computer.
/// </remarks>
[TestFixture]
public sealed class DocumentWriterTests
{
    private const string SENTENCE = "The team agreed on the plan: ä ß € é ø ş ł ж 日本 한.";
    private const string MARKDOWN = $"## Plan\n\n{SENTENCE}";
    private const string DISCLOSURE = "**Written by AI.**";

    private static readonly WordPlaceholderFallbackOptions PLACEHOLDERS = new(UnfilledFieldsBehavior.KEEP_SAMPLE, CultureInfo.GetCultureInfo("en-US"), new DateOnly(2026, 12, 24));

    private string folder = string.Empty;
    private RustService rustService = null!;

    private string TemplatePath => Path.Join(this.folder, "Vorlage.docx");

    private string TargetPath => Path.Join(this.folder, "Protokoll ä ß € é ø ş ł ж 日本 한.docx");

    [SetUp]
    public async Task CreateTemplate()
    {
        this.folder = Directory.CreateDirectory(Path.Join(TestHost.DATA_DIRECTORY, $"documents größe 日本 {Guid.NewGuid():N}")).FullName;
        this.rustService = new RustService(PandocTestRuntime.WithoutPandoc(this.folder));

        await using var template = Create(new TestWordFormTemplateOptions(Placeholders: true));
        await using var file = File.Create(this.TemplatePath);
        await template.CopyToAsync(file);
    }

    [TearDown]
    public void DeleteFolder()
    {
        this.rustService.Dispose();
        Directory.Delete(this.folder, true);
    }

    [Test]
    public async Task WithoutAPlanTheTextGoesIntoThePlaceholderOfTheContent()
    {
        var result = await this.WriteAsync(MARKDOWN);

        var paragraphs = this.ReadParagraphs();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(DocumentWriteOutcome.WRITTEN));
            Assert.That(result.LacksItsPlan, Is.False, "Nobody was asked for a plan.");
            Assert.That(paragraphs, Does.Contain("Plan").And.Contain(SENTENCE).And.Contain(SAMPLE_SUBJECT));
            Assert.That(paragraphs.IndexOf("Written by AI."), Is.GreaterThan(paragraphs.IndexOf(SENTENCE)), "The notice that AI generated the text ends it.");
        }
    }

    [Test]
    public async Task ADocumentWithItsPlanLacksNothing()
    {
        var reading = await WordDocumentFile.ReadOutlineAsync(this.TemplatePath, NullLogger.Instance, CancellationToken.None);
        var plan = WordPlaceholderFallback.PlanOf(WordPlaceholderLayout.Of(reading.Outline), 2, PLACEHOLDERS.Today, PLACEHOLDERS.Culture)!;
        var filling = new WordTemplateFilling(plan, reading.Map.Fingerprints, PLACEHOLDERS.UnfilledFields, PLACEHOLDERS.Culture);

        var result = await this.WriteAsync(MARKDOWN, _ => Task.FromResult(new DocumentTemplateFillingPreparation(filling, DocumentTemplateFillingIssue.NONE, true)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(DocumentWriteOutcome.WRITTEN));
            Assert.That(result.FillResult?.Outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(result.LacksItsPlan, Is.False);
            Assert.That(this.ReadParagraphs(), Does.Contain(SENTENCE).And.Contain("Written by AI."));
        }
    }

    [Test]
    public async Task WithoutTheExpectedPlanTheTextIsWrittenAllTheSame()
    {
        var result = await this.WriteAsync(MARKDOWN, _ => Task.FromResult(DocumentTemplateFillingPreparation.Failed(DocumentTemplateFillingIssue.NO_PROVIDER, true)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(DocumentWriteOutcome.WRITTEN));
            Assert.That(result.LacksItsPlan, Is.True);
            Assert.That(result.Preparation?.Issue, Is.EqualTo(DocumentTemplateFillingIssue.NO_PROVIDER), "Whoever asked for the document tells the user why.");
            Assert.That(this.ReadParagraphs(), Does.Contain(SENTENCE));
        }
    }

    [Test]
    public async Task ATemplateWhichChangesWhileItIsPlannedGetsTheTextWithoutThePlan()
    {
        var reading = await WordDocumentFile.ReadOutlineAsync(this.TemplatePath, NullLogger.Instance, CancellationToken.None);
        var plan = WordPlaceholderFallback.PlanOf(WordPlaceholderLayout.Of(reading.Outline), 2, PLACEHOLDERS.Today, PLACEHOLDERS.Culture)!;
        var filling = new WordTemplateFilling(plan, reading.Map.Fingerprints, PLACEHOLDERS.UnfilledFields, PLACEHOLDERS.Culture, "The hash of an earlier version");

        var result = await this.WriteAsync(MARKDOWN, _ => Task.FromResult(new DocumentTemplateFillingPreparation(filling, DocumentTemplateFillingIssue.NONE, true)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(DocumentWriteOutcome.WRITTEN));
            Assert.That(result.FillResult?.Outcome, Is.EqualTo(WordFillOutcome.TEMPLATE_DIFFERS_FROM_ANALYSIS));
            Assert.That(result.LacksItsPlan, Is.True);
            Assert.That(this.ReadParagraphs(), Does.Contain(SENTENCE));
        }
    }

    [Test]
    public async Task WithoutPandocOnlyTheFormulasOfATemplateStayLatex()
    {
        var result = await this.WriteAsync("The energy is $E = mc^2$.");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(DocumentWriteOutcome.WRITTEN));
            Assert.That(result.FormulaOutcome, Is.EqualTo(WordFormulaOutcome.NO_PANDOC));
            Assert.That(this.ReadParagraphs(), Does.Contain("The energy is $E = mc^2$."));
        }
    }

    [TestCase(FileExportFormat.MICROSOFT_WORD)]
    [TestCase(FileExportFormat.OPEN_DOCUMENT_TEXT)]
    public async Task WithoutPandocNoDocumentComesAboutWithoutATemplate(FileExportFormat format)
    {
        var result = await DocumentWriter.WriteAsync(new DocumentWriteRequest(MARKDOWN, string.Empty, format, this.TargetPath), this.rustService, NullLogger.Instance, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(DocumentWriteOutcome.CONVERSION_FAILED));
            Assert.That(File.Exists(this.TargetPath), Is.False);
        }
    }

    [Test]
    public async Task ACanceledPlanLeavesTheTargetAsItWas()
    {
        await File.WriteAllTextAsync(this.TargetPath, "An earlier document");
        var request = this.RequestOf(MARKDOWN, _ => Task.FromResult(DocumentTemplateFillingPreparation.Failed(DocumentTemplateFillingIssue.NO_USABLE_ANSWER, true)));

        await Assert.CatchAsync<OperationCanceledException>(async () => await DocumentWriter.WriteAsync(request, this.rustService, NullLogger.Instance, new CancellationToken(true)));

        Assert.That(await File.ReadAllTextAsync(this.TargetPath), Is.EqualTo("An earlier document"));
    }

    [Test]
    public void ATextWhichTheParserRefusesCannotGoIntoATemplate()
    {
        var deeplyNested = new string('>', 300) + " A quote within quotes.";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => WordContent.Of(deeplyNested), Throws.Exception, "The parser of Markdown refuses text which nests too deeply.");
            Assert.That(DocumentWriter.ContentOf(deeplyNested, string.Empty, NullLogger.Instance), Is.Null, "Whoever asked for the document tells the user instead of ending without a word.");
            Assert.That(DocumentWriter.ContentOf(MARKDOWN, DISCLOSURE, NullLogger.Instance)?.Disclosure, Is.Not.Empty);
        }
    }

    private Task<DocumentWriteResult> WriteAsync(string markdown, Func<CancellationToken, Task<DocumentTemplateFillingPreparation>>? prepareFillingAsync = null) =>
        DocumentWriter.WriteAsync(this.RequestOf(markdown, prepareFillingAsync), this.rustService, NullLogger.Instance, CancellationToken.None);

    private DocumentWriteRequest RequestOf(string markdown, Func<CancellationToken, Task<DocumentTemplateFillingPreparation>>? prepareFillingAsync)
    {
        var template = new DocumentWriteTemplate(this.TemplatePath, WordContent.Of(markdown, DISCLOSURE), MarkdownWordConverter.HeadingLevelsOf(markdown), PLACEHOLDERS, prepareFillingAsync);
        return new DocumentWriteRequest(markdown, DISCLOSURE, FileExportFormat.MICROSOFT_WORD, this.TargetPath, template);
    }

    private List<string> ReadParagraphs()
    {
        using var document = WordprocessingDocument.Open(this.TargetPath, false);
        return document.MainDocumentPart!.Document!.Body!.Descendants<W.Paragraph>().Select(paragraph => paragraph.InnerText).ToList();
    }
}