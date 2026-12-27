using AIStudio.Tools.FileReading;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

namespace AIStudio.Tests.Tools.FileSearch;

/// <summary>
/// Checks how Read File writes the content of a part for the model, and how it keeps a part within a number of characters.
/// </summary>
[TestFixture]
public sealed class FilePartTextTests
{
    private static readonly FileFacts TEXT = new("text", FileReadUnit.LINE, null, []);

    private static readonly FileFacts CSV = new("csv", FileReadUnit.LINE, null, []);

    private static readonly FileFacts PDF = new("pdf", FileReadUnit.PAGE, 12, []);

    private static readonly FileFacts WORD = new("docx", FileReadUnit.ESTIMATED_PAGE, null, []);

    private static readonly FileFacts PRESENTATION = new("pptx", FileReadUnit.SLIDE, 8, []);

    private static readonly FileFacts WORKBOOK = new("xlsx", FileReadUnit.ROW, null, ["Q1 ä", "Q2 日本"]);

    private static readonly FileFacts WEB_PAGE = new("html", FileReadUnit.CHARACTER, null, []);

    [Test]
    public void LinesComeNumberedInAFenceWhichNoContentCloses()
    {
        var content = FilePartText.Write(TEXT, [new("a ``` b", 3, null), new("ä ß € é ø ş ł ж 日本 한 a\u0308", 4, null)], new FilePartRequest(From: 3));

        Assert.That(content, Is.EqualTo("````\n3: a ``` b\n4: ä ß € é ø ş ł ж 日本 한 a\u0308\n````"));
    }

    [Test]
    public void TheLinesOfACsvFileNameTheirLanguage()
    {
        var content = FilePartText.Write(CSV, [new("name;city", 1, null), new("Ada;Köln", 5, null)], new FilePartRequest(From: 5, WithFirstLine: true));

        Assert.That(content, Is.EqualTo("```csv\n1: name;city\n5: Ada;Köln\n```"), "The first line comes along with its own number.");
    }

    [Test]
    public void AUnitWhichGoesOnBehindSkippedCharactersIsMarkedAsContinued()
    {
        var request = new FilePartRequest(From: 4, To: 5, SkipCharacters: 100);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(FilePartText.Write(TEXT, [new("rest of four", 4, null), new("five", 5, null)], request), Is.EqualTo("```\n4 (continued): rest of four\n5: five\n```"));
            Assert.That(FilePartText.Write(WORD, [new("rest of page four", 4, null)], request), Is.EqualTo("## Page 4 (estimated, continued)\n\nrest of page four"));
            Assert.That(FilePartText.Write(TEXT, [new("rest", 1, null)], new FilePartRequest(SkipCharacters: 100)), Is.EqualTo("```\n1 (continued): rest\n```"), "Without a range, a part starts at the first unit.");
        }
    }

    [Test]
    public void PagesAndSlidesComeWithHeadings()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(FilePartText.Write(PDF, [new("Text of page 2\n\n", 2, null), new("Text of page 3", 3, null)], new FilePartRequest(From: 2, To: 3)), Is.EqualTo("## Page 2\n\nText of page 2\n\n## Page 3\n\nText of page 3"));
            Assert.That(FilePartText.Write(WORD, [new("Text", 7, null)], new FilePartRequest(From: 7)), Is.EqualTo("## Page 7 (estimated)\n\nText"), "The pages of a Word file are estimated.");
            Assert.That(FilePartText.Write(PRESENTATION, [new("Agenda", 1, null)], new FilePartRequest()), Is.EqualTo("## Slide 1\n\nAgenda"));
        }
    }

    [Test]
    public void EverySheetComesWithItsNameAndItsRows()
    {
        var content = FilePartText.Write(WORKBOOK, [new("a,b", 1, "Q1 ä"), new("c,d", 2, "Q1 ä"), new("e,f", 1, "Q2 日本")], new FilePartRequest());

        Assert.That(content, Is.EqualTo("## Sheet 'Q1 ä'\n\n```csv\n1: a,b\n2: c,d\n```\n\n## Sheet 'Q2 日本'\n\n```csv\n1: e,f\n```"));
    }

    [Test]
    public void AFileWithoutUnitsComesAsItIs()
    {
        var segments = new List<FilePartSegment> { new("<p>Hello</p>", null, null), new(" world", null, null) };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(FilePartText.Write(WEB_PAGE, segments, new FilePartRequest()), Is.EqualTo("<p>Hello</p> world"));
            Assert.That(FilePartText.SectionsOf(WEB_PAGE, segments, new FilePartRequest()), Is.EqualTo(new[] { new FilePartSection(null, "<p>Hello</p> world") }), "A file without units names no range.");
            Assert.That(FilePartText.SectionsOf(WEB_PAGE, [], new FilePartRequest()), Is.Empty);
        }
    }

    /// <remarks>
    /// Each section becomes a passage below the answer, see FilePassages, so that the user reads what the AI got from
    /// each range. The first line came along without being asked for, so it counts to no range, but the AI read it with
    /// the first one.
    /// </remarks>
    [Test]
    public void TheSectionsLeaveOutTheFirstLineWhichCameAlongOnlyFromTheirRanges()
    {
        var request = new FilePartRequest(From: 5, WithFirstLine: true);
        var lines = FilePartText.SectionsOf(CSV, [new("name;city", 1, null), new("x", 5, null), new("y", 6, null)], request);
        var sheets = FilePartText.SectionsOf(WORKBOOK, [new("a", 1, "Q1 ä"), new("b", 2, "Q1 ä"), new("c", 1, "Q2 日本")], new FilePartRequest());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Is.EqualTo(new[] { new FilePartSection(new FilePartRange(null, 5, 6), FilePartText.Write(CSV, [new("name;city", 1, null), new("x", 5, null), new("y", 6, null)], request)) }));
            Assert.That(sheets.Select(section => section.Range), Is.EqualTo(new[] { new FilePartRange("Q1 ä", 1, 2), new FilePartRange("Q2 日本", 1, 1) }), "Rows start anew in every sheet, so each sheet is a range of its own.");
            Assert.That(sheets.Select(section => section.Text), Is.EqualTo(new[] { "## Sheet 'Q1 ä'\n\n```csv\n1: a\n2: b\n```", "## Sheet 'Q2 日本'\n\n```csv\n1: c\n```" }), "Each sheet keeps its heading, as the AI read it.");
            Assert.That(FilePartText.SectionsOf(PDF, [new("Seite zehn", 10, null), new("Seite elf", 11, null)], new FilePartRequest(From: 10)).Single().Range, Is.EqualTo(new FilePartRange(null, 10, 11)));
        }
    }

    [Test]
    public void APartKeepsTheWholeUnitsWhichFit()
    {
        var segments = Enumerable.Range(1, 10).Select(number => new FilePartSegment($"line {number}", number, null)).ToList();

        // "```\n" and "\n```" around three lines like "1: line 1\n":
        var kept = FilePartText.KeepWithin(TEXT, segments, new FilePartRequest(), 40);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(kept.Segments.Select(segment => segment.Unit), Is.EqualTo(new int?[] { 1, 2, 3 }));
            Assert.That(kept.Rest, Is.EqualTo(new FilePartRequest(From: 4)), "The next part starts at the first unit left out.");
            Assert.That(kept.LeftOutFirstLine, Is.False);
            Assert.That(FilePartText.Write(TEXT, kept.Segments, new FilePartRequest()).Length, Is.LessThanOrEqualTo(40));
        }
    }

    [Test]
    public void APartWhichFitsIsKeptWhole()
    {
        var segments = new List<FilePartSegment> { new("one", 1, null) };

        var kept = FilePartText.KeepWithin(TEXT, segments, new FilePartRequest(), 1_000);

        Assert.That(kept, Is.EqualTo(new KeptFilePart(segments, null, false)));
    }

    [Test]
    public void AUnitWhichDoesNotFitIsCutBehindASpace()
    {
        var request = new FilePartRequest(To: 3);

        // The fence and the number take 11 characters, which leaves 14 for the line:
        var kept = FilePartText.KeepWithin(TEXT, [new("alpha beta gamma delta", 1, null), new("two", 2, null)], request, 25);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(kept.Segments.Select(segment => segment.Content), Is.EqualTo(new[] { "alpha beta " }));
            Assert.That(kept.Rest, Is.EqualTo(new FilePartRequest(From: 1, To: 3, SkipCharacters: 11)), "The next part goes on behind the characters kept, inside the same range.");
        }
    }

    [Test]
    public void AUnitWhichDoesNotFitIsCutBehindALineBreak()
    {
        var kept = FilePartText.KeepWithin(PDF, [new("first paragraph\nsecond paragraph", 3, null)], new FilePartRequest(From: 3), 32);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(kept.Segments.Select(segment => segment.Content), Is.EqualTo(new[] { "first paragraph\n" }));
            Assert.That(kept.Rest, Is.EqualTo(new FilePartRequest(From: 3, SkipCharacters: 16)));
        }
    }

    [Test]
    public void ACutNeverSplitsACharacter()
    {
        // The fence and the number take 11 characters, which leaves 3 for the line, in the middle of the emoji:
        var kept = FilePartText.KeepWithin(TEXT, [new("ab😀cd", 1, null)], new FilePartRequest(), 14);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(kept.Segments.Select(segment => segment.Content), Is.EqualTo(new[] { "ab" }));
            Assert.That(kept.Rest?.SkipCharacters, Is.EqualTo(2));
        }
    }

    [Test]
    public void AContinuedPartGoesOnBehindAllCharactersReceived()
    {
        var request = new FilePartRequest(From: 4, SkipCharacters: 100);

        var kept = FilePartText.KeepWithin(TEXT, [new("alpha beta gamma delta", 4, null)], request, 36);

        Assert.That(kept.Rest, Is.EqualTo(new FilePartRequest(From: 4, SkipCharacters: 111)), "The characters of an earlier part count as well.");
    }

    [Test]
    public void AFirstLineWhichDoesNotFitIsLeftOutInsteadOfTheRange()
    {
        var request = new FilePartRequest(From: 5, WithFirstLine: true);
        var segments = new List<FilePartSegment> { new(new string('h', 50), 1, null), new("x,y", 5, null), new("z,w", 6, null) };

        var kept = FilePartText.KeepWithin(CSV, segments, request, 30);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(kept.Segments.Select(segment => segment.Unit), Is.EqualTo(new int?[] { 5, 6 }), "The rows of the range matter more than the names of the columns.");
            Assert.That(kept.Rest, Is.Null, "The range fits without the first line.");
            Assert.That(kept.LeftOutFirstLine, Is.True);
        }
    }

    [Test]
    public void ACutOfAWorkbookGoesOnInTheSheetWhereItStopped()
    {
        var segments = new List<FilePartSegment> { new("a", 1, "Q1 ä"), new("b", 1, "Q2 日本"), new("c", 2, "Q2 日本") };

        var kept = FilePartText.KeepWithin(WORKBOOK, segments, new FilePartRequest(), 40);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(kept.Segments.Select(segment => segment.SheetName), Is.EqualTo(new[] { "Q1 ä" }));
            Assert.That(kept.Rest, Is.EqualTo(new FilePartRequest(From: 1, Sheet: "Q2 日本")), "A workbook goes on with the sheet left out, from its first row.");
        }
    }

    [Test]
    public void TheFormulasOfAWorkbookTakeRoomAndStayWithTheirRows()
    {
        var segments = Enumerable.Range(1, 9).Select(row => new FilePartSegment($"{row};x", row, "Q1 ä")).ToList();
        var formulas = FormulasOf(Formula("C", 2, 4, "=A2*Zins"), Formula("C", 5, 9, "=A5*Zins*Zins"));
        var whole = LengthOf(segments, formulas);

        var fits = FilePartText.KeepWithin(WORKBOOK, segments, new FilePartRequest(), whole, formulas);
        var cut = FilePartText.KeepWithin(WORKBOOK, segments, new FilePartRequest(), whole - 1, formulas);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fits.Rest, Is.Null);
            Assert.That(fits.Formulas, Is.SameAs(formulas));
            Assert.That(cut.Segments.Select(segment => segment.Unit), Is.EqualTo(new int?[] { 1, 2, 3, 4, 5, 6, 7, 8 }), "Without its formulas, the content would fit whole.");
            Assert.That(cut.Rest, Is.EqualTo(new FilePartRequest(From: 9, Sheet: "Q1 ä")));
            Assert.That(cut.Formulas?.Sheets.Single().Formulas.Select(formula => $"{formula.FirstRow}-{formula.LastRow}"), Is.EqualTo(new[] { "2-4", "5-8" }));
        }
    }

    [Test]
    public void ARowWhoseFormulasDoNotFitComesWithoutThem()
    {
        var segments = new List<FilePartSegment> { new("a;1", 1, "Q1 ä"), new("b;2", 2, "Q1 ä") };
        var formulas = FormulasOf(Formula("B", 1, 1, $"=1&\"{new string('x', 500)}\""));

        var first = FilePartText.KeepWithin(WORKBOOK, segments, new FilePartRequest(), 100, formulas);
        var last = FilePartText.KeepWithin(WORKBOOK, [segments[0]], new FilePartRequest(), 100, formulas);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.Segments, Is.EqualTo(new[] { segments[0] }));
            Assert.That(first.Rest, Is.EqualTo(new FilePartRequest(From: 2, Sheet: "Q1 ä")), "Reading on with the same row would never get past it.");
            Assert.That(FileFormulasDescription.Describe(first.Formulas), Is.Null);
            Assert.That(FileFormulasDescription.DescribeIssues(first.Formulas), Is.EqualTo(new[] { "The formulas of row 1 in the sheet 'Q1 ä' did not all fit into this part, and the others are missing." }));
            Assert.That(last.Rest, Is.Null, "Nothing follows.");
            Assert.That(last.Formulas?.Sheets.Single().IncompleteRow, Is.EqualTo(1));
        }
    }

    [Test]
    public void ARowWhichIsCutHasItsFormulasInTheRest()
    {
        var formulas = FormulasOf(Formula("B", 1, 1, "=1+1"));

        var kept = FilePartText.KeepWithin(WORKBOOK, [new($"{string.Concat(Enumerable.Repeat("Wort ", 60))};2", 1, "Q1 ä")], new FilePartRequest(), 100, formulas);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(kept.Rest?.SkipCharacters, Is.GreaterThan(0));
            Assert.That(FileFormulasDescription.Describe(kept.Formulas), Is.Null, "The model reads on in the same row and gets them there.");
            Assert.That(FileFormulasDescription.DescribeIssues(kept.Formulas), Is.Empty);
        }
    }

    [Test]
    public void WithoutTheFirstLineItsFormulasStayAwayAsWell()
    {
        var segments = new List<FilePartSegment> { new(new string('h', 200), 1, "Q1 ä"), new("x;2", 5, "Q1 ä") };
        var formulas = FormulasOf(Formula("A", 1, 1, "=TODAY()"), Formula("B", 2, 9, "=A2"));

        var kept = FilePartText.KeepWithin(WORKBOOK, segments, new FilePartRequest(From: 5, Sheet: "Q1 ä", WithFirstLine: true), 180, formulas);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(kept.LeftOutFirstLine, Is.True);
            Assert.That(kept.Segments, Is.EqualTo(new[] { segments[1] }));
            Assert.That(kept.Formulas?.Sheets.Single().Formulas.Select(formula => formula.Formula), Is.EqualTo(new[] { "=A2" }));
        }
    }

    [Test]
    public void FormulasWithoutAnyRowAreAllOrNothing()
    {
        var formulas = FormulasOf(Formula("A", 1, 1, "=TODAY()"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(FilePartText.KeepWithin(WORKBOOK, [], new FilePartRequest(), 1_000, formulas).Formulas, Is.SameAs(formulas));
            Assert.That(FilePartText.KeepWithin(WORKBOOK, [], new FilePartRequest(), 10, formulas).Formulas, Is.Null);
        }
    }

    [Test]
    public void AFileWithoutUnitsGoesOnBehindTheCharactersKept()
    {
        var kept = FilePartText.KeepWithin(WEB_PAGE, [new("first words ", null, null), new("more words here", null, null)], new FilePartRequest(SkipCharacters: 7), 20);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(string.Concat(kept.Segments.Select(segment => segment.Content)), Is.EqualTo("first words "));
            Assert.That(kept.Rest, Is.EqualTo(new FilePartRequest(SkipCharacters: 19)));
        }
    }

    private static int LengthOf(IReadOnlyList<FilePartSegment> segments, FileFormulas formulas) => FilePartText.Write(WORKBOOK, segments, new FilePartRequest()).Length + FileFormulasDescription.Write(formulas).Length;

    private static FileFormulas FormulasOf(params FileFormula[] formulas) => new() { Sheets = [new() { SheetName = "Q1 ä", FirstColumn = "A", Formulas = [..formulas] }], Names = [new() { Name = "Zins", Target = "Inputs!$B$2" }] };

    private static FileFormula Formula(string column, int firstRow, int lastRow, string formula) => new() { Column = column, FirstRow = firstRow, LastRow = lastRow, Formula = formula };
}