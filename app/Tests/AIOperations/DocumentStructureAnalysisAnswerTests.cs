using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.Tools.Word;

namespace AIStudio.Tests.AIOperations;

/// <summary>
/// Checks how the analysis of a Word template reads what a model answered about its outline.
/// </summary>
/// <remarks>
/// An export overwrites what the analysis names, so an answer counts only when it fits the outline exactly.
/// </remarks>
[TestFixture]
public sealed class DocumentStructureAnalysisAnswerTests
{
    /// <summary>
    /// A made-up outline: a subject line and a date before the text, a check box and a list in the text, and a last
    /// section of two columns.
    /// </summary>
    private static readonly WordTemplateOutline OUTLINE = new()
    {
        Language = "en-US",
        Slots =
        [
            new() { Id = "S1", Kind = WordSlotKind.PARAGRAPH, Type = "text", Block = "B1", Sample = "Sample subject" },
            new() { Id = "S2", Kind = WordSlotKind.FIELD, Type = "DATE", Block = "B2" },
            new() { Id = "S3", Kind = WordSlotKind.FORM_FIELD, Type = "checkbox", Block = "B4" },
            new() { Id = "S4", Kind = WordSlotKind.CONTENT_CONTROL, Type = "dropdown", Block = "B4", Choices = ["Draft", "Final"] },
        ],
        Blocks = Enumerable.Range(1, 8).Select(number => new WordOutlineBlock { Id = $"B{number}", Section = number <= 5 ? 1 : 2 }).ToList(),
        Sections =
        [
            new() { Number = 1, FirstBlock = "B1", LastBlock = "B5", ColumnWidths = [9000] },
            new() { Number = 2, FirstBlock = "B6", LastBlock = "B8", ColumnWidths = [6000, 2939] },
        ],
    };

    [Test]
    public void AnAnswerWhichFitsTheOutlineIsRead()
    {
        const string ANSWER = """
                              Here is the analysis:

                              ```json
                              {"document_kind": "letter", "language": "de-DE", "slots": [
                                {"id": "S2", "role": "VALUE", "meaning": "date of the letter", "value_type": "DATE"},
                                {"id": "S1", "role": "VALUE", "meaning": "subject", "value_type": "TEXT"},
                                {"id": "S3", "role": "FIXED", "meaning": "urgent", "value_type": "CHECKBOX"},
                                {"id": "S4", "role": "SAMPLE", "meaning": "status", "value_type": "CHOICE"}],
                               "regions": [
                                {"first_block": "B6", "last_block": "B8", "kind": "ALIGNED_COLUMNS", "meaning": "items", "columns": ["item", "note"]},
                                {"first_block": "B3", "last_block": "B3", "kind": "FLOW", "meaning": "text of the letter"}]}
                              ```
                              """;

        var result = DocumentStructureAnalysisOperation.ReadAnswer(ANSWER, OUTLINE);
        Assert.That(result.IsAnswered, Is.True, result.Reason);

        var structure = result.Structure!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(structure.DocumentKind, Is.EqualTo("letter"));
            Assert.That(structure.Language, Is.EqualTo("de-DE"));
            Assert.That(structure.Slots.Select(slot => slot.Id), Is.EqualTo(new[] { "S1", "S2", "S3", "S4" }), "The slots follow the order of the outline.");
            Assert.That(structure.Slots[1].Role, Is.EqualTo(DocumentSlotRole.VALUE));
            Assert.That(structure.Slots[1].Meaning, Is.EqualTo("date of the letter"));
            Assert.That(structure.Slots[1].ValueType, Is.EqualTo(DocumentValueType.DATE));
            Assert.That(structure.Slots[3].Role, Is.EqualTo(DocumentSlotRole.SAMPLE));
            Assert.That(structure.Regions.Select(region => region.Id), Is.EqualTo(new[] { "R1", "R2" }));
            Assert.That(structure.Regions.Select(region => region.FirstBlock), Is.EqualTo(new[] { "B3", "B6" }), "The regions follow the order of the body.");
            Assert.That(structure.Regions[1].Kind, Is.EqualTo(DocumentRegionKind.ALIGNED_COLUMNS));
            Assert.That(structure.Regions[1].Columns, Is.EqualTo(new[] { "item", "note" }));
        }
    }

    [Test]
    public void ASlotWhichTheModelLeftOutIsFixedText()
    {
        var result = DocumentStructureAnalysisOperation.ReadAnswer("""{"document_kind": "letter", "slots": [{"id": "S1", "role": "VALUE", "meaning": "subject", "value_type": "TEXT"}], "regions": []}""", OUTLINE);
        Assert.That(result.IsAnswered, Is.True, result.Reason);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Structure!.Slots.Select(slot => slot.Role), Is.EqualTo(new[] { DocumentSlotRole.VALUE, DocumentSlotRole.FIXED, DocumentSlotRole.FIXED, DocumentSlotRole.FIXED }));
            Assert.That(result.Structure.Language, Is.EqualTo(OUTLINE.Language), "Without a language of the model, the template states it.");
        }
    }

    [Test]
    public void TheOutlineDecidesAboutCheckBoxesAndLists()
    {
        const string ANSWER = """
                              {"document_kind": "form", "slots": [
                                {"id": "S1", "role": "value", "meaning": "subject", "value_type": "choice"},
                                {"id": "S3", "role": "Value", "meaning": "urgent", "value_type": "text"},
                                {"id": "S4", "role": "VALUE", "meaning": "status", "value_type": "multiline text"}],
                               "regions": []}
                              """;

        var result = DocumentStructureAnalysisOperation.ReadAnswer(ANSWER, OUTLINE);
        Assert.That(result.IsAnswered, Is.True, result.Reason);
        Assert.That(result.Structure!.Slots.Select(slot => slot.ValueType), Is.EqualTo(new[] { DocumentValueType.TEXT, DocumentValueType.TEXT, DocumentValueType.CHECKBOX, DocumentValueType.CHOICE }), "A slot without a list takes no choice, and a check box takes a check, whatever the model wrote, in whatever case.");
    }

    [TestCase("Here is no JSON.", TestName = "No JSON at all")]
    [TestCase("""{"slots": [{"id": "S9", "role": "VALUE", "meaning": "x", "value_type": "TEXT"}], "regions": []}""", TestName = "A slot the outline does not have")]
    [TestCase("""{"slots": [{"id": "S1", "role": "VALUE", "meaning": "x", "value_type": "TEXT"}, {"id": "S1", "role": "FIXED", "meaning": "x", "value_type": "TEXT"}], "regions": []}""", TestName = "A slot named twice")]
    [TestCase("""{"slots": [{"id": "S1", "role": "IMPORTANT", "meaning": "x", "value_type": "TEXT"}], "regions": []}""", TestName = "An unknown role")]
    [TestCase("""{"slots": [{"id": "S1", "role": "VALUE", "meaning": "x", "value_type": "COLOR"}], "regions": []}""", TestName = "An unknown kind of value")]
    [TestCase("""{"slots": [], "regions": [{"first_block": "B3", "last_block": "B99", "kind": "FLOW", "meaning": "x"}]}""", TestName = "A block the outline does not have")]
    [TestCase("""{"slots": [], "regions": [{"first_block": "B5", "last_block": "B3", "kind": "FLOW", "meaning": "x"}]}""", TestName = "A region which runs backward")]
    [TestCase("""{"slots": [], "regions": [{"first_block": "B3", "last_block": "B5", "kind": "FLOW", "meaning": "x"}, {"first_block": "B5", "last_block": "B6", "kind": "FLOW", "meaning": "y"}]}""", TestName = "Regions which overlap")]
    [TestCase("""{"slots": [], "regions": [{"first_block": "B3", "last_block": "B5", "kind": "TABLE", "meaning": "x"}]}""", TestName = "An unknown kind of region")]
    [TestCase("""{"slots": [{"id": "S2", "role": "VALUE", "meaning": "date", "value_type": "DATE"}], "regions": [{"first_block": "B1", "last_block": "B3", "kind": "FLOW", "meaning": "x"}]}""", TestName = "A region over a value")]
    [TestCase("""{"slots": [], "regions": [{"first_block": "B3", "last_block": "B5", "kind": "ALIGNED_COLUMNS", "meaning": "x", "columns": ["a", "b"]}]}""", TestName = "Aligned columns in a section of one column")]
    [TestCase("""{"slots": [], "regions": [{"first_block": "B6", "last_block": "B8", "kind": "ALIGNED_COLUMNS", "meaning": "x", "columns": ["a"]}]}""", TestName = "Aligned columns of another number")]
    [TestCase("""{"slots": [], "regions": [{"first_block": "B5", "last_block": "B7", "kind": "ALIGNED_COLUMNS", "meaning": "x", "columns": ["a", "b"]}]}""", TestName = "Aligned columns across sections")]
    public void AnAnswerWhichDoesNotFitTheOutlineIsNoAnswer(string answer)
    {
        var result = DocumentStructureAnalysisOperation.ReadAnswer(answer, OUTLINE);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsAnswered, Is.False);
            Assert.That(result.Structure, Is.Null);
            Assert.That(result.Reason, Is.Not.Empty);
        }
    }

    [Test]
    public void AFixedSlotMayLieInARegion()
    {
        var result = DocumentStructureAnalysisOperation.ReadAnswer("""{"slots": [{"id": "S3", "role": "FIXED", "meaning": "x", "value_type": "CHECKBOX"}], "regions": [{"first_block": "B3", "last_block": "B5", "kind": "FLOW", "meaning": "sample text"}]}""", OUTLINE);
        Assert.That(result.IsAnswered, Is.True, result.Reason);
        Assert.That(result.Structure!.DocumentKind, Is.EqualTo("document"), "Without a kind of the model, the template is a document.");
    }
}