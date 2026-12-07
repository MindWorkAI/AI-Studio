using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.Settings;
using AIStudio.Tests.Tools.Word;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.Word;

using DocumentFormat.OpenXml.Packaging;

using static AIStudio.Tests.Tools.Word.TestWordFormTemplate;

namespace AIStudio.Tests.Tools.DocumentTemplateFilling;

[TestFixture]
public sealed class DocumentTemplateStructureServiceTests
{
    [Test]
    public void TheFilterReachesTheTextsOfTables()
    {
        var outline = Read(new TestWordFormTemplateOptions(RowsTable: true, RowsTableHeader: true));
        var texts = DocumentTemplateStructureService.TextsOf(outline).Select(text => text.Text).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(texts, Does.Contain($"{SAMPLE_ENTRY} 1").And.Contain($"{SAMPLE_NOTE} 2").And.Contain(MORE_ROWS), "The cells of a table pass the filter.");
            Assert.That(texts.Count(text => text == ENTRY_COLUMN_LABEL), Is.EqualTo(2), "The header row and the label above the column pass the filter.");
        }
    }

    [Test]
    public void TheFilterPutsTheFilteredTextsBack()
    {
        var outline = Read(new TestWordFormTemplateOptions(RowsTable: true));
        foreach (var text in DocumentTemplateStructureService.TextsOf(outline))
            text.Write("filtered");

        var table = outline.Blocks.Single(block => block.Kind is WordBlockKind.TABLE).Table!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(table.Rows.SelectMany(row => row), Has.All.EqualTo("filtered"));
            Assert.That(table.ColumnLabels, Has.All.EqualTo("filtered"));
        }
    }

    [Test]
    public void TheFilterReachesTheLastRowsOfALongTable()
    {
        const string SUM = "Sample net";
        var outline = Read(new TestWordFormTemplateOptions(RowsTable: true));
        var table = outline.Blocks.Single(block => block.Kind is WordBlockKind.TABLE).Table!;
        table.LastRows = [["Net", SUM]];

        var texts = DocumentTemplateStructureService.TextsOf(outline).ToList();
        Assert.That(texts.Select(text => text.Text), Does.Contain(SUM), "The rows at the end of a table pass the filter as well.");

        foreach (var text in texts)
            text.Write("filtered");

        Assert.That(table.LastRows.SelectMany(row => row), Has.All.EqualTo("filtered"));
    }

    [Test]
    public void TheFilterReachesTheTextsWhichTheAnalysisWrites()
    {
        var structure = new DocumentStructure
        {
            DocumentKind = "letter",
            Language = "en-US",
            Slots = [new DocumentSlotMeaning { Id = "S1", Role = DocumentSlotRole.VALUE, Meaning = "date of the letter", ValueType = DocumentValueType.DATE }],
            Regions = [new DocumentRegion { Id = "R1", FirstBlock = "B2", LastBlock = "B3", Kind = DocumentRegionKind.ALIGNED_COLUMNS, Meaning = "entries", Columns = ["entry", "note"] }],
        };

        var texts = DocumentTemplateStructureService.TextsOf(structure).ToList();
        Assert.That(texts.Select(text => text.Text), Is.EquivalentTo(new[] { "letter", "date of the letter", "entries", "entry", "note" }), "The AI task which fills the template reads what the analysis wrote, which may repeat instructions of the template.");

        foreach (var text in texts)
            text.Write("filtered");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(structure.DocumentKind, Is.EqualTo("filtered"));
            Assert.That(structure.Slots.Single().Meaning, Is.EqualTo("filtered"));
            Assert.That(structure.Regions.Single().Meaning, Is.EqualTo("filtered"));
            Assert.That(structure.Regions.Single().Columns, Has.All.EqualTo("filtered"));
            Assert.That(structure.Language, Is.EqualTo("en-US"), "The language is a language tag, which the answer checks instead.");
        }
    }

    [Test]
    public void DeletingAWordTemplateLetsItsAnalysisGo()
    {
        var deleted = TemplateOf("Letter.dotx");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(DocumentTemplateStructureService.LosesItsAnalysis(deleted, []), Is.True);
            Assert.That(DocumentTemplateStructureService.LosesItsAnalysis(deleted, [TemplateOf("Report.dotx")]), Is.True, "Another file has an analysis of its own.");
        }
    }

    [Test]
    public void DeletingATemplateKeepsTheAnalysisWhichAnotherTemplateStillUses()
    {
        var deleted = TemplateOf("Letter.dotx");
        var organization = TemplateOf("Letter.dotx") with { IsEnterpriseConfiguration = true };
        Assert.That(DocumentTemplateStructureService.LosesItsAnalysis(deleted, [organization]), Is.False, "The template of the organization still uses the file.");
    }

    [Test]
    public void DeletingAPowerPointTemplateForgetsNothing()
    {
        Assert.That(DocumentTemplateStructureService.LosesItsAnalysis(TemplateOf("Slides.potx"), []), Is.False, "No export analyzes a PowerPoint template.");
    }

    private static DocumentTemplate TemplateOf(string fileName) => new(1, Guid.NewGuid().ToString(), Path.GetFileNameWithoutExtension(fileName), Path.Combine(Path.GetTempPath(), "templates", fileName));

    private static WordTemplateOutline Read(TestWordFormTemplateOptions options)
    {
        using var stream = Create(options);
        using var document = WordprocessingDocument.Open(stream, false);
        return WordTemplateOutlineReader.Read(document).Outline;
    }
}