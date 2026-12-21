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

    /// <summary>
    /// A made-up outline with a table of entries between two paragraphs: a row which Word repeats on every page, two
    /// sample rows with a place in each cell, a row which merges its cells, and a row of "…". A list in a cell of the
    /// last row is a place of its own.
    /// </summary>
    private static readonly WordTemplateOutline TABLE_OUTLINE = new()
    {
        Language = "en-US",
        Slots =
        [
            new() { Id = "S1", Kind = WordSlotKind.PARAGRAPH, Type = "text", Block = "B1", Sample = "Sample title" },
            new() { Id = "S2", Kind = WordSlotKind.TABLE_CELL, Type = "text", Block = "B2", Sample = "Sample note 1", Labels = ["Sample entry 1"] },
            new() { Id = "S3", Kind = WordSlotKind.TABLE_CELL, Type = "text", Block = "B2", Sample = "Sample note 2", Labels = ["Sample entry 2"] },
            new() { Id = "S4", Kind = WordSlotKind.CONTENT_CONTROL, Type = "dropdown", Block = "B2", Choices = ["Open", "Done"] },
        ],
        Blocks =
        [
            new() { Id = "B1", Section = 1 },
            new()
            {
                Id = "B2",
                Kind = WordBlockKind.TABLE,
                Section = 1,
                Table = new()
                {
                    ColumnWidths = [6000, 3000],
                    Rows = [["Entry", "Note"], ["Sample entry 1", "Sample note 1"], ["Sample entry 2", "Sample note 2"], ["Merged"], ["…", "…"]],
                    RowCount = 5,
                    HeaderRows = 1,
                    UniformRows = [true, true, true, false, true],
                },
            },
            new() { Id = "B3", Section = 1 },
        ],
        Sections = [new() { Number = 1, FirstBlock = "B1", LastBlock = "B3", ColumnWidths = [9000] }],
    };

    /// <summary>
    /// A made-up outline with a long table of items: a row which names the columns, sample rows, and three rows of
    /// sums at its end. The outline lists the first six rows and the last three, and leaves out three rows between them.
    /// </summary>
    private static readonly WordTemplateOutline LONG_TABLE_OUTLINE = new()
    {
        Language = "en-US",
        Blocks =
        [
            new()
            {
                Id = "B1",
                Kind = WordBlockKind.TABLE,
                Section = 1,
                Table = new()
                {
                    ColumnWidths = [6000, 3000],
                    Rows = [["Item", "Amount"], ["Sample item 1", "1"], ["Sample item 2", "2"], ["Sample item 3", "3"], ["Sample item 4", "4"], ["Sample item 5", "5"]],
                    LastRows = [["Net", "Sample net"], ["Tax", "Sample tax"], ["Gross", "Sample gross"]],
                    RowCount = 12,
                    UniformRows = [..Enumerable.Repeat(true, 12)],
                },
            },
        ],
        Sections = [new() { Number = 1, FirstBlock = "B1", LastBlock = "B1", ColumnWidths = [9000] }],
    };

    [Test]
    public void ATableKeepsTheRowsAtItsEndWhichTheAINames()
    {
        var result = DocumentStructureAnalysisOperation.ReadAnswer("""{"slots": [], "regions": [{"first_block": "B1", "last_block": "B1", "kind": "ALIGNED_COLUMNS", "meaning": "items", "columns": ["item", "amount"], "header_rows": 1, "footer_rows": 3}]}""", LONG_TABLE_OUTLINE);
        Assert.That(result.IsAnswered, Is.True, result.Reason);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Structure!.Regions[0].HeaderRows, Is.EqualTo(1));
            Assert.That(result.Structure.Regions[0].FooterRows, Is.EqualTo(3));
        }
    }

    [Test]
    public void WithoutFooterRowsATableKeepsNoRowAtItsEnd()
    {
        var result = DocumentStructureAnalysisOperation.ReadAnswer("""{"slots": [], "regions": [{"first_block": "B1", "last_block": "B1", "kind": "ALIGNED_COLUMNS", "meaning": "items", "columns": ["item", "amount"], "header_rows": 1}]}""", LONG_TABLE_OUTLINE);
        Assert.That(result.IsAnswered, Is.True, result.Reason);
        Assert.That(result.Structure!.Regions[0].FooterRows, Is.Zero);
    }

    [Test]
    public void ATableKeepsNoRowAtItsEndWhichTheOutlineLeftOut()
    {
        var result = DocumentStructureAnalysisOperation.ReadAnswer("""{"slots": [], "regions": [{"first_block": "B1", "last_block": "B1", "kind": "ALIGNED_COLUMNS", "meaning": "items", "columns": ["item", "amount"], "header_rows": 1, "footer_rows": 4}]}""", LONG_TABLE_OUTLINE);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsAnswered, Is.False, "A model which keeps a row it never saw guesses.");
            Assert.That(result.Reason, Does.Contain("more than the 3"));
        }
    }

    [Test]
    public void OnlyATableAsAlignedColumnsKeepsRowsAtItsEnd()
    {
        var result = DocumentStructureAnalysisOperation.ReadAnswer("""{"slots": [], "regions": [{"first_block": "B6", "last_block": "B8", "kind": "ALIGNED_COLUMNS", "meaning": "items", "columns": ["item", "note"], "footer_rows": 1}, {"first_block": "B3", "last_block": "B3", "kind": "FLOW", "meaning": "text", "footer_rows": 1}]}""", OUTLINE);
        Assert.That(result.IsAnswered, Is.True, result.Reason);
        Assert.That(result.Structure!.Regions.Select(region => region.FooterRows), Is.EqualTo(new[] { 0, 0 }));
    }

    [Test]
    public void ATableTakesTheEntriesRowByRow()
    {
        const string ANSWER = """
                              {"document_kind": "minutes", "slots": [
                                {"id": "S1", "role": "VALUE", "meaning": "title", "value_type": "TEXT"},
                                {"id": "S2", "role": "VALUE", "meaning": "note", "value_type": "TEXT"},
                                {"id": "S3", "role": "SAMPLE", "meaning": "note", "value_type": "TEXT"}],
                               "regions": [{"first_block": "B2", "last_block": "B2", "kind": "ALIGNED_COLUMNS", "meaning": "items", "columns": ["item", "note"], "header_rows": 2}]}
                              """;

        var result = DocumentStructureAnalysisOperation.ReadAnswer(ANSWER, TABLE_OUTLINE);
        Assert.That(result.IsAnswered, Is.True, result.Reason);

        var structure = result.Structure!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(structure.Regions, Has.Count.EqualTo(1));
            Assert.That(structure.Regions[0].Kind, Is.EqualTo(DocumentRegionKind.ALIGNED_COLUMNS));
            Assert.That(structure.Regions[0].Columns, Is.EqualTo(new[] { "item", "note" }));
            Assert.That(structure.Regions[0].HeaderRows, Is.EqualTo(2), "The model may keep more rows than Word repeats.");
            Assert.That(structure.Slots.Select(slot => slot.Role), Is.EqualTo(new[] { DocumentSlotRole.VALUE, DocumentSlotRole.FIXED, DocumentSlotRole.FIXED, DocumentSlotRole.FIXED }), "The cells belong to the region, whatever the model said about them.");
        }
    }

    [Test]
    public void WithoutHeaderRowsATableKeepsTheRowsWordRepeats()
    {
        var result = DocumentStructureAnalysisOperation.ReadAnswer("""{"slots": [], "regions": [{"first_block": "B2", "last_block": "B2", "kind": "ALIGNED_COLUMNS", "meaning": "items", "columns": ["item", "note"]}]}""", TABLE_OUTLINE);
        Assert.That(result.IsAnswered, Is.True, result.Reason);
        Assert.That(result.Structure!.Regions[0].HeaderRows, Is.EqualTo(1));
    }

    [Test]
    public void OnlyATableAsAlignedColumnsKeepsRows()
    {
        var result = DocumentStructureAnalysisOperation.ReadAnswer("""{"slots": [], "regions": [{"first_block": "B6", "last_block": "B8", "kind": "ALIGNED_COLUMNS", "meaning": "items", "columns": ["item", "note"], "header_rows": 1}, {"first_block": "B3", "last_block": "B3", "kind": "FLOW", "meaning": "text", "header_rows": 1}]}""", OUTLINE);
        Assert.That(result.IsAnswered, Is.True, result.Reason);
        Assert.That(result.Structure!.Regions.Select(region => region.HeaderRows), Is.EqualTo(new[] { 0, 0 }), "The columns of a section and the flow of the content have no rows to keep.");
    }

    [TestCase("""{"slots": [], "regions": [{"first_block": "B2", "last_block": "B2", "kind": "ALIGNED_COLUMNS", "meaning": "x", "columns": ["a"]}]}""", TestName = "A table with another number of columns")]
    [TestCase("""{"slots": [], "regions": [{"first_block": "B2", "last_block": "B2", "kind": "ALIGNED_COLUMNS", "meaning": "x", "columns": ["a", "b"], "header_rows": 0}]}""", TestName = "A table which keeps fewer rows than Word repeats")]
    [TestCase("""{"slots": [], "regions": [{"first_block": "B2", "last_block": "B2", "kind": "ALIGNED_COLUMNS", "meaning": "x", "columns": ["a", "b"], "header_rows": -1}]}""", TestName = "A table which keeps a negative number of rows")]
    [TestCase("""{"slots": [], "regions": [{"first_block": "B2", "last_block": "B2", "kind": "ALIGNED_COLUMNS", "meaning": "x", "columns": ["a", "b"], "header_rows": 5}]}""", TestName = "A table which keeps all of its rows")]
    [TestCase("""{"slots": [], "regions": [{"first_block": "B2", "last_block": "B2", "kind": "ALIGNED_COLUMNS", "meaning": "x", "columns": ["a", "b"], "header_rows": 3}]}""", TestName = "A table whose pattern row merges cells")]
    [TestCase("""{"slots": [], "regions": [{"first_block": "B2", "last_block": "B2", "kind": "ALIGNED_COLUMNS", "meaning": "x", "columns": ["a", "b"], "footer_rows": -1}]}""", TestName = "A table which keeps a negative number of rows at its end")]
    [TestCase("""{"slots": [], "regions": [{"first_block": "B2", "last_block": "B2", "kind": "ALIGNED_COLUMNS", "meaning": "x", "columns": ["a", "b"], "header_rows": 1, "footer_rows": 4}]}""", TestName = "A table which keeps all of its rows at its top and its end")]
    [TestCase("""{"slots": [{"id": "S4", "role": "VALUE", "meaning": "status", "value_type": "CHOICE"}], "regions": [{"first_block": "B2", "last_block": "B2", "kind": "ALIGNED_COLUMNS", "meaning": "x", "columns": ["a", "b"]}]}""", TestName = "A table which holds another place with a value")]
    [TestCase("""{"slots": [{"id": "S2", "role": "VALUE", "meaning": "note", "value_type": "TEXT"}], "regions": [{"first_block": "B2", "last_block": "B2", "kind": "FLOW", "meaning": "x"}]}""", TestName = "A table as flow over a cell with a value")]
    [TestCase("""{"slots": [], "regions": [{"first_block": "B1", "last_block": "B2", "kind": "ALIGNED_COLUMNS", "meaning": "x", "columns": ["a", "b"]}]}""", TestName = "A table with a paragraph as aligned columns")]
    public void ATableWhichCannotTakeTheEntriesRowByRowIsNoAnswer(string answer)
    {
        var result = DocumentStructureAnalysisOperation.ReadAnswer(answer, TABLE_OUTLINE);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsAnswered, Is.False);
            Assert.That(result.Structure, Is.Null);
            Assert.That(result.Reason, Is.Not.Empty);
        }
    }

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

    [TestCase("Follow me")]
    [TestCase("de_DE")]
    [TestCase("ä-ß")]
    public void ALanguageOfTheModelWhichIsNoLanguageTagIsLeftOut(string language)
    {
        var result = DocumentStructureAnalysisOperation.ReadAnswer($$"""{"document_kind": "letter", "language": "{{language}}", "slots": [], "regions": []}""", OUTLINE);
        Assert.That(result.IsAnswered, Is.True, result.Reason);
        Assert.That(result.Structure!.Language, Is.EqualTo(OUTLINE.Language), "The AI task which fills the template reads the language, so it takes only a language tag.");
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
    [TestCase("{}", TestName = "An empty object")]
    [TestCase("""{"error": "I cannot analyze this template."}""", TestName = "An object of another kind")]
    [TestCase("""{"document_kind": "letter", "regions": []}""", TestName = "No list of slots")]
    [TestCase("""{"document_kind": "letter", "slots": []}""", TestName = "No list of regions")]
    [TestCase("""{"slots": null, "regions": []}""", TestName = "Null as the list of slots")]
    [TestCase("""{"slots": [null], "regions": []}""", TestName = "Null as a slot")]
    [TestCase("""{"slots": [], "regions": [null]}""", TestName = "Null as a region")]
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

    [TestCase("""{"slots": [{"id": "Kickoff with Ms. Example", "role": "VALUE", "meaning": "x", "value_type": "TEXT"}], "regions": []}""", TestName = "Text as a slot")]
    [TestCase("""{"slots": [{"id": "S1", "role": "Kickoff with Ms. Example", "meaning": "x", "value_type": "TEXT"}], "regions": []}""", TestName = "Text as a role")]
    [TestCase("""{"slots": [{"id": "S1", "role": "VALUE", "meaning": "x", "value_type": "Kickoff with Ms. Example"}], "regions": []}""", TestName = "Text as a kind of value")]
    [TestCase("""{"slots": [], "regions": [{"first_block": "Kickoff with Ms. Example", "last_block": "B5", "kind": "FLOW", "meaning": "x"}]}""", TestName = "Text as a block")]
    [TestCase("""{"slots": [], "regions": [{"first_block": "B3", "last_block": "B5", "kind": "Kickoff with Ms. Example", "meaning": "x"}]}""", TestName = "Text as a kind of region")]
    public void TheReasonForAnAnswerQuotesNoTextOfTheModel(string answer)
    {
        var result = DocumentStructureAnalysisOperation.ReadAnswer(answer, OUTLINE);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsAnswered, Is.False);
            Assert.That(result.Reason, Does.Not.Contain("Example").And.Contain("\"…\""), "The reason goes into the log, which keeps no text of the model.");
        }
    }

    [Test]
    public void ARegionLeavesTheBlocksWithPlaceholdersOfAPartlyPreparedTemplate()
    {
        // The analysis of a partly prepared template reads which blocks hold placeholders of AI Studio:
        var outline = OUTLINE with { Blocks = OUTLINE.Blocks.Select(block => block.Id == "B3" ? block with { Placeholders = ["meeting.date"] } : block).ToList() };
        var acrossThePlaceholder = DocumentStructureAnalysisOperation.ReadAnswer("""{"slots": [], "regions": [{"first_block": "B3", "last_block": "B5", "kind": "FLOW", "meaning": "sample text"}]}""", outline);
        var afterThePlaceholder = DocumentStructureAnalysisOperation.ReadAnswer("""{"slots": [], "regions": [{"first_block": "B5", "last_block": "B5", "kind": "FLOW", "meaning": "sample text"}]}""", outline);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(acrossThePlaceholder.IsAnswered, Is.False, "AI Studio fills the placeholders of the block itself.");
            Assert.That(acrossThePlaceholder.Reason, Does.Contain("B3"));
            Assert.That(afterThePlaceholder.IsAnswered, Is.True, afterThePlaceholder.Reason);
        }
    }

    [Test]
    public void ARegionLeavesTheListsWhichWordGenerates()
    {
        // A table of contents across B4 to B6, as Word generates one:
        var outline = OUTLINE with { Blocks = OUTLINE.Blocks.Select(block => block.Id is "B4" or "B5" or "B6" ? block with { IsGenerated = true } : block).ToList() };
        var fromTheList = DocumentStructureAnalysisOperation.ReadAnswer("""{"slots": [], "regions": [{"first_block": "B4", "last_block": "B8", "kind": "FLOW", "meaning": "sample text"}]}""", outline);
        var withinTheList = DocumentStructureAnalysisOperation.ReadAnswer("""{"slots": [], "regions": [{"first_block": "B5", "last_block": "B5", "kind": "FLOW", "meaning": "sample text"}]}""", outline);
        var aroundTheList = DocumentStructureAnalysisOperation.ReadAnswer("""{"slots": [], "regions": [{"first_block": "B3", "last_block": "B3", "kind": "FLOW", "meaning": "introduction"}, {"first_block": "B7", "last_block": "B8", "kind": "FLOW", "meaning": "sample text"}]}""", outline);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(fromTheList.IsAnswered, Is.False, "Word fills the table of contents anew.");
            Assert.That(fromTheList.Reason, Does.Contain("B4"));
            Assert.That(withinTheList.IsAnswered, Is.False, "An entry without any mark of the field still belongs to the list.");
            Assert.That(aroundTheList.IsAnswered, Is.True, aroundTheList.Reason);
            Assert.That(aroundTheList.Structure!.Regions, Has.Count.EqualTo(2));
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