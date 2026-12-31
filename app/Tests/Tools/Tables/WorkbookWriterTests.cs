using System.IO.Compression;

using AIStudio.Tools.Rust;
using AIStudio.Tools.Tables;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Validation;

using TableColumn = AIStudio.Tools.Tables.TableColumn;

namespace AIStudio.Tests.Tools.Tables;

/// <summary>
/// Checks the Excel files AI Studio writes, read back with the Open XML SDK: that they follow the format, and that every
/// cell holds what the table says.
/// </summary>
[TestFixture]
public sealed class WorkbookWriterTests
{
    private const string SCRIPTS = "ä ß € é ø ş ł ж 日本 한 😀 a\u0308";

    private static readonly DateTime CREATED = new(2026, 12, 25, 10, 30, 0, DateTimeKind.Utc);

    [Test]
    public void EveryCellKeepsItsValueAndItsType()
    {
        using var file = Write(Table(
            [new("Artikel", TableColumnType.TEXT), new("Preis €", TableColumnType.NUMBER), new("Ab", TableColumnType.DATE), new("Lieferbar", TableColumnType.BOOLEAN)],
            [SCRIPTS, "-1234.5", "2026-12-25", "true"],
            ["007", "1.5E-10", "", "false"],
            ["", "", "", ""]));

        using var document = SpreadsheetDocument.Open(file, isEditable: false);
        var rows = RowsOf(document);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(document), Is.Empty);
            Assert.That(rows, Has.Count.EqualTo(4));
            Assert.That(rows[0].Elements<Cell>().Select(cell => cell.InnerText), Is.EqualTo(new[] { "Artikel", "Preis €", "Ab", "Lieferbar" }));
            Assert.That(rows[1].Elements<Cell>().Select(cell => cell.InnerText), Is.EqualTo(new[] { SCRIPTS, "-1234.5", "46381", "1" }));
            Assert.That(rows[1].Elements<Cell>().Select(cell => cell.DataType?.InnerText), Is.EqualTo(new[] { "inlineStr", null, null, "b" }));
            Assert.That(rows[1].Elements<Cell>().Select(cell => cell.CellReference?.Value), Is.EqualTo(new[] { "A2", "B2", "C2", "D2" }));
            Assert.That(rows[2].Elements<Cell>().Select(cell => $"{cell.CellReference} {cell.InnerText}"), Is.EqualTo(new[] { "A3 007", "B3 1.5E-10", "D3 0" }), "An empty cell is left out.");
            Assert.That(rows[3].Elements<Cell>(), Is.Empty);
        }
    }

    [TestCase("=1+1")]
    [TestCase("=HYPERLINK(\"https://example.org\")")]
    [TestCase("@SUM(A1:A2)")]
    [TestCase(" mit Leerzeichen ")]
    [TestCase("Spalte\tTab")]
    [TestCase("<b>&amp;</b>")]
    [TestCase("]]>")]
    public void ATextStaysTheTextItIs(string text)
    {
        using var file = Write(Table([new("Text", TableColumnType.TEXT)], [text]));

        using var document = SpreadsheetDocument.Open(file, isEditable: false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(document), Is.Empty);
            Assert.That(RowsOf(document)[1].InnerText, Is.EqualTo(text));
            Assert.That(document.WorkbookPart!.WorksheetParts.Single().Worksheet!.Descendants<CellFormula>(), Is.Empty);
        }
    }

    [TestCase("Zeile 1\r\nZeile 2\rZeile 3\nZeile 4", "Zeile 1\nZeile 2\nZeile 3\nZeile 4", Description = "Excel breaks a line within a cell at a single LF.")]
    [TestCase("_x000A_", "_x005F_x000A_", Description = "Excel would read this text as a line break.")]
    [TestCase("a_x0041__x0042_", "a_x005F_x0041__x005F_x0042_")]
    [TestCase("max_x_value", "max_x_value")]
    public void ATextIsWrittenTheWayExcelReadsIt(string text, string expected)
    {
        using var file = Write(Table([new("Text", TableColumnType.TEXT)], [text]));

        using var document = SpreadsheetDocument.Open(file, isEditable: false);
        Assert.That(RowsOf(document)[1].InnerText, Is.EqualTo(expected));
    }

    [Test]
    public void TheHeaderIsBoldAndStaysInSight()
    {
        using var file = Write(Table([new("Text", TableColumnType.TEXT), new("Tag", TableColumnType.DATE)], ["a\nb", "2026-12-25"], [new string('a', 100), ""], ["kurz", ""]));

        using var document = SpreadsheetDocument.Open(file, isEditable: false);
        var sheet = document.WorkbookPart!.WorksheetParts.Single().Worksheet!;
        var rows = RowsOf(document);
        var pane = sheet.Descendants<Pane>().Single();
        var stylesheet = document.WorkbookPart.WorkbookStylesPart!.Stylesheet!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(document), Is.Empty);
            Assert.That(pane.State?.Value, Is.EqualTo(PaneStateValues.Frozen));
            Assert.That(pane.VerticalSplit?.Value, Is.EqualTo(1));
            Assert.That(rows[0].Elements<Cell>().Select(cell => IsBold(stylesheet, cell)), Is.All.True);
            Assert.That(rows.Skip(1).SelectMany(row => row.Elements<Cell>()).Select(cell => IsBold(stylesheet, cell)), Is.All.False);
            Assert.That(FormatOf(stylesheet, rows[1].Elements<Cell>().Last()).NumberFormatId?.Value, Is.EqualTo(14), "The short date of the language of the user.");
            Assert.That(rows.SelectMany(row => row.Elements<Cell>()).Select(cell => FormatOf(stylesheet, cell).Alignment?.Vertical?.Value), Is.All.EqualTo(VerticalAlignmentValues.Top), "Next to a text with several lines, the other cells of the row begin at its first one.");
            Assert.That(rows.Skip(1).Select(row => FormatOf(stylesheet, row.Elements<Cell>().First()).Alignment?.WrapText?.Value ?? false), Is.EqualTo(new[] { true, true, false }), "Only a text with several lines or a long one is wrapped.");
            Assert.That(sheet.Descendants<Column>().Select(column => column.Width?.Value), Is.EqualTo(new double[] { 62, 13 }));
        }
    }

    [Test]
    public void ANumberHasTheFormatOfItsColumnAndKeepsItsDigits()
    {
        var table = Table(
            [new("Jahr", TableColumnType.NUMBER), new("Zins", TableColumnType.NUMBER, FormatOf("0.0%")), new("Guthaben", TableColumnType.NUMBER, FormatOf("#,##0.00 €")), new("Urteil", TableColumnType.FORMULA, FormatOf("$0")), new("Gebühr", TableColumnType.NUMBER, FormatOf("#,##0.00 €"))],
            ["2026", "0.0345", "=1000*B2", "=\"hoch\"", ""]) with { Inputs = [new("Startkapital", TableColumnType.NUMBER, "1000", FormatOf("#,##0.00 €")), new("Anteil", TableColumnType.NUMBER, "0.5", FormatOf("0.00E+00")), new("Beginn", TableColumnType.DATE, "2026-12-25")] };
        var computed = new ComputedTable(table, [Result(2, 3, "1000*B2", SpreadsheetCell.Of(34.499999)), Result(2, 4, "\"hoch\"", SpreadsheetCell.OfText("hoch"))], ["Startkapital", "Anteil", "Beginn"]);

        using var file = Write(computed, "Tabelle");

        using var document = SpreadsheetDocument.Open(file, isEditable: false);
        var stylesheet = document.WorkbookPart!.WorkbookStylesPart!.Stylesheet!;
        var sheets = document.WorkbookPart.Workbook!.Sheets!.Elements<Sheet>().Select(sheet => ((WorksheetPart)document.WorkbookPart.GetPartById(sheet.Id!.Value!)).Worksheet!).ToList();
        var cells = sheets[0].Descendants<Row>().Last().Elements<Cell>().ToList();
        var inputs = sheets[1].Descendants<Row>().Skip(1).Select(row => row.Elements<Cell>().Last()).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(document), Is.Empty);
            Assert.That(cells.Select(cell => cell.CellValue?.Text), Is.EqualTo(new[] { "2026", "0.0345", "34.499999", "hoch" }));
            Assert.That(cells.Select(cell => CodeOf(stylesheet, cell)), Is.EqualTo(new[] { null, "0.0%", "#,##0.00\" €\"", null }), "Neither a column without a format nor a text gets one.");
            Assert.That(inputs.Select(cell => CodeOf(stylesheet, cell)), Is.EqualTo(new[] { "#,##0.00\" €\"", "0.00E+00", null }));
            Assert.That(FormatOf(stylesheet, inputs[^1]).NumberFormatId?.Value, Is.EqualTo(14));
            Assert.That(stylesheet.NumberingFormats!.Elements<NumberingFormat>().Select(format => format.NumberFormatId?.Value), Is.EqualTo(new uint?[] { 164, 165, 166, 167 }), "The same format is there once.");
            Assert.That(cells.Select(cell => FormatOf(stylesheet, cell).Alignment?.Vertical?.Value), Is.All.EqualTo(VerticalAlignmentValues.Top));
        }
    }

    [TestCase("#,##0.00 €", 1234567890.5, 24, Description = "1,234,567,890.50 € has 18 characters. Four more leave room for a longer result, since Excel shows ##### in place of a number which does not fit.")]
    [TestCase("0.0%", 0.035, 13, Description = "No column is narrower than a date.")]
    public void AColumnIsWideEnoughForItsNumbers(string format, double result, int expectedWidth)
    {
        using var file = Write(new ComputedTable(Table([new("Wert", TableColumnType.NUMBER, FormatOf(format))], ["=1*1"]), [Result(2, 1, "1*1", SpreadsheetCell.Of(result))], []));

        using var document = SpreadsheetDocument.Open(file, isEditable: false);
        Assert.That(document.WorkbookPart!.WorksheetParts.Single().Worksheet!.Descendants<Column>().Single().Width?.Value, Is.EqualTo(expectedWidth));
    }

    [Test]
    public void AFileWithoutFormatsHoldsNone()
    {
        using var file = Write(Table([new("Wert", TableColumnType.NUMBER)], ["1"]));

        using var document = SpreadsheetDocument.Open(file, isEditable: false);
        Assert.That(document.WorkbookPart!.WorkbookStylesPart!.Stylesheet!.NumberingFormats, Is.Null);
    }

    [Test]
    public void WideCharactersGetAWiderColumn()
    {
        using var file = Write(Table([new("Name", TableColumnType.TEXT)], [new string('日', 20)]));

        using var document = SpreadsheetDocument.Open(file, isEditable: false);
        Assert.That(document.WorkbookPart!.WorksheetParts.Single().Worksheet!.Descendants<Column>().Single().Width?.Value, Is.EqualTo(42));
    }

    [Test]
    public void ATableWithoutRowsHoldsItsHeader()
    {
        using var file = Write(Table([new("Preis €", TableColumnType.NUMBER), new("Artikel", TableColumnType.TEXT)]));

        using var document = SpreadsheetDocument.Open(file, isEditable: false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(document), Is.Empty);
            Assert.That(RowsOf(document).Single().InnerText, Is.EqualTo("Preis €Artikel"));
        }
    }

    [Test]
    public void ThePropertiesNameTheTimeAndTheNotice()
    {
        using var withNotice = Write(Table([new("Text", TableColumnType.TEXT)]), "Von <KI> erstellt & geprüft 日本");
        using var withoutNotice = Write(Table([new("Text", TableColumnType.TEXT)]));

        using var document = SpreadsheetDocument.Open(withNotice, isEditable: false);
        using var plainDocument = SpreadsheetDocument.Open(withoutNotice, isEditable: false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(document.PackageProperties.Description, Is.EqualTo("Von <KI> erstellt & geprüft 日本"));
            Assert.That(document.PackageProperties.Created?.ToUniversalTime(), Is.EqualTo(CREATED));
            Assert.That(plainDocument.PackageProperties.Description, Is.Null.Or.Empty);
            Assert.That(document.WorkbookPart!.Workbook!.Descendants<Sheet>().Single().Name?.Value, Is.EqualTo("Blatt <1> & 日本"));
        }
    }

    [Test]
    public void AStoppedCallStopsWithinTheTable()
    {
        var stopped = new CancellationToken(canceled: true);
        var file = new MemoryStream();

        Assert.That(() => WorkbookWriter.Write(file, ComputedTable.WithoutFormulas(Table([new("Text", TableColumnType.TEXT)], ["a"])), "Blatt", string.Empty, CREATED, stopped), Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public void EveryFormulaStandsNextToItsResult()
    {
        var table = Table(
            [new("Preis", TableColumnType.NUMBER), new("Fällig", TableColumnType.DATE), new("Teuer", TableColumnType.BOOLEAN), new("Urteil", TableColumnType.FORMULA)],
            ["=1/3", "=B3+1", "=A2>1", "=IF(C2,\"hoch\",\"niedrig\")"],
            ["=IF(A2>1,A2,\"\")", "2026-12-25", "true", "=SUM(A2)"]);
        using var file = Write(new ComputedTable(
            table,
            [
                Result(2, 1, "1/3", SpreadsheetCell.Of(1.0 / 3.0)),
                Result(2, 2, "B3+1", SpreadsheetCell.Of(46_382.0)),
                Result(2, 3, "A2>1", SpreadsheetCell.Of(false)),
                Result(2, 4, "IF(C2,\"hoch\",\"niedrig\")", new(SpreadsheetCellKind.TEXT, Text: "niedrig")),
                Result(3, 1, "IF(A2>1,A2,\"\")", new(SpreadsheetCellKind.TEXT, Text: string.Empty)),
                Result(3, 4, "SUM(A2)", SpreadsheetCell.Of(-0.0)),
            ],
            []));

        using var document = SpreadsheetDocument.Open(file, isEditable: false);
        var cells = RowsOf(document).Skip(1).SelectMany(row => row.Elements<Cell>()).ToList();
        var formulas = cells.Where(cell => cell.CellFormula is not null).ToList();
        var stylesheet = document.WorkbookPart!.WorkbookStylesPart!.Stylesheet!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(document), Is.Empty);
            Assert.That(formulas.Select(cell => $"{cell.CellReference} {cell.CellFormula!.Text}"), Is.EqualTo(new[] { "A2 1/3", "B2 B3+1", "C2 A2>1", "D2 IF(C2,\"hoch\",\"niedrig\")", "A3 IF(A2>1,A2,\"\")", "D3 SUM(A2)" }));
            Assert.That(formulas.Select(cell => cell.CellValue?.Text), Is.EqualTo(new[] { "0.3333333333333333", "46382", "0", "niedrig", "", "0" }), "Every formula has a result, or a program which does not compute finds an empty cell.");
            Assert.That(formulas.Select(cell => cell.DataType?.InnerText), Is.EqualTo(new[] { null, null, "b", "str", "str", null }));
            Assert.That(FormatOf(stylesheet, formulas[1]).NumberFormatId?.Value, Is.EqualTo(14), "The number of a day looks like a date.");
            Assert.That(document.WorkbookPart.Workbook!.CalculationProperties?.FullCalculationOnLoad?.Value, Is.True, "Excel computes everything once more, so its results count.");
            Assert.That(document.WorkbookPart.WorksheetParts.Single().Worksheet!.Descendants<Column>().Select(column => column.Width?.Value), Is.All.EqualTo(13), "The many digits of a result widen no column.");
        }
    }

    [Test]
    public void ATextWhichAFormulaPutsTogetherIsWrittenTheWayExcelReadsIt()
    {
        var table = Table([new("Adresse", TableColumnType.FORMULA)], ["=\"a\"&CHAR(10)&\"_x0041_\""], ["=REPT"]);
        using var file = Write(new ComputedTable(
            table,
            [
                Result(2, 1, "\"a\"&CHAR(10)&\"_x0041_\"", new(SpreadsheetCellKind.TEXT, Text: "a\n_x0041_")),
                Result(3, 1, "B1", new(SpreadsheetCellKind.TEXT, Text: new string('日', 40))),
            ],
            []));

        using var document = SpreadsheetDocument.Open(file, isEditable: false);
        var cells = RowsOf(document).Skip(1).Select(row => row.Elements<Cell>().Single()).ToList();
        var stylesheet = document.WorkbookPart!.WorkbookStylesPart!.Stylesheet!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(cells[0].CellValue?.Text, Is.EqualTo("a\n_x005F_x0041_"));
            Assert.That(cells.Select(cell => FormatOf(stylesheet, cell).Alignment?.WrapText?.Value), Is.All.True);
            Assert.That(document.WorkbookPart.WorksheetParts.Single().Worksheet!.Descendants<Column>().Single().Width?.Value, Is.EqualTo(62));
        }
    }

    [Test]
    public void TheInputValuesStandWithTheirNamesOnASheetOfTheirOwn()
    {
        var table = Table([new("Zins", TableColumnType.NUMBER)], ["=1000*Zinssatz"]) with
        {
            Inputs = [new("Zinssatz", TableColumnType.NUMBER, "0.035"), new("Größe日本", TableColumnType.TEXT, "007"), new("Beginn", TableColumnType.DATE, "2026-12-25"), new("Fest", TableColumnType.BOOLEAN, "true")],
        };
        using var file = Write(new ComputedTable(table, [Result(2, 1, "1000*Zinssatz", SpreadsheetCell.Of(35.0))], ["Zinssatz", "Größe日本", "Beginn", "Fest"]), "O'Neill & Söhne");

        using var document = SpreadsheetDocument.Open(file, isEditable: false);
        var workbook = document.WorkbookPart!.Workbook!;
        var sheets = workbook.Descendants<Sheet>().ToList();
        var inputs = ((WorksheetPart)document.WorkbookPart.GetPartById(sheets[1].Id!.Value!)).Worksheet!;
        var stylesheet = document.WorkbookPart.WorkbookStylesPart!.Stylesheet!;
        var values = inputs.Descendants<Row>().Skip(1).Select(row => row.Elements<Cell>().Last()).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(document), Is.Empty);
            Assert.That(sheets.Select(sheet => sheet.Name?.Value), Is.EqualTo(new[] { "O'Neill & Söhne", "Inputs" }), "The table comes first.");
            Assert.That(inputs.Descendants<Row>().Select(row => string.Join('|', row.Elements<Cell>().Select(cell => cell.InnerText))), Is.EqualTo(new[] { "Name|Value", "Zinssatz|0.035", "Größe日本|007", "Beginn|46381", "Fest|1" }));
            Assert.That(values.Select(cell => cell.DataType?.InnerText), Is.EqualTo(new[] { null, "inlineStr", null, "b" }));
            Assert.That(FormatOf(stylesheet, values[2]).NumberFormatId?.Value, Is.EqualTo(14));
            Assert.That(workbook.DefinedNames!.Elements<DefinedName>().Select(name => $"{name.Name} {name.Text}"), Is.EqualTo(new[] { "Zinssatz 'Inputs'!$B$2", "Größe日本 'Inputs'!$B$3", "Beginn 'Inputs'!$B$4", "Fest 'Inputs'!$B$5" }));
            Assert.That(document.WorkbookPart.WorksheetParts.SelectMany(part => part.Worksheet!.Descendants<SheetView>()).Count(view => view.TabSelected?.Value ?? false), Is.EqualTo(1), "With two selected sheets, Excel would change both at once.");
        }
    }

    [TestCase("inputs", "Inputs 2")]
    [TestCase("Inputs 2", "Inputs")]
    public void TwoSheetsNeverHaveTheSameName(string tableSheetName, string expected) => Assert.That(WorkbookInputSheet.NextTo(tableSheetName).Name, Is.EqualTo(expected));

    [Test]
    public void AFileWithoutFormulasHoldsNothingAboutThem()
    {
        using var file = Write(Table([new("Text", TableColumnType.TEXT), new("Wert", TableColumnType.NUMBER)], ["=1+1", "2"]));

        using var document = SpreadsheetDocument.Open(file, isEditable: false);
        var workbook = document.WorkbookPart!.Workbook!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(workbook.Descendants<Sheet>().ToList(), Has.Count.EqualTo(1));
            Assert.That(workbook.DefinedNames, Is.Null);
            Assert.That(workbook.CalculationProperties, Is.Null);
        }
    }

    [Test]
    public void TheContentTypesComeFirstInTheFile()
    {
        using var file = Write(Table([new("Text", TableColumnType.TEXT)], ["a"]));

        using var archive = new ZipArchive(file, ZipArchiveMode.Read);
        Assert.That(archive.Entries[0].FullName, Is.EqualTo("[Content_Types].xml"), "Some programs recognize the type of the file by its first entry.");
    }

    [Test]
    public void SeveralTablesStandOnSheetsOfTheirOwn()
    {
        var money = FormatOf("#,##0.00 €");
        using var file = Write(
            new WorkbookSheet("Werte", ComputedTable.WithoutFormulas(Table([new("1", TableColumnType.NUMBER, money)], ["1.5"], ["-2"]))),
            new WorkbookSheet("Exakt", ComputedTable.WithoutFormulas(Table([new("1", TableColumnType.TEXT)], ["3/2"], ["-2"]))));

        using var document = SpreadsheetDocument.Open(file, isEditable: false);
        var workbook = document.WorkbookPart!;
        var sheets = workbook.Workbook!.Descendants<Sheet>().ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(document), Is.Empty);
            Assert.That(sheets.Select(sheet => sheet.Name?.Value), Is.EqualTo(new[] { "Werte", "Exakt" }));
            Assert.That(sheets.Select(sheet => string.Join(' ', SheetOf(workbook, sheet).Descendants<Cell>().Select(cell => cell.InnerText))), Is.EqualTo(new[] { "1 1.5 -2", "1 3/2 -2" }));
            Assert.That(CodeOf(workbook.WorkbookStylesPart!.Stylesheet!, SheetOf(workbook, sheets[0]).Descendants<Cell>().Last()), Is.EqualTo(money.Code));
            Assert.That(sheets.Select(sheet => SheetOf(workbook, sheet).Descendants<SheetView>().Single().TabSelected?.Value), Is.EqualTo(new bool?[] { true, null }));
        }
    }

    [Test]
    public void OnlyTheMeasuredRowsMakeAColumnWider()
    {
        var table = ComputedTable.WithoutFormulas(Table([new("Text", TableColumnType.TEXT)], [new string('a', 20)], [new string('b', 40)]));

        using var measured = Write(new WorkbookSheet("Text", table) { MeasuredRowCount = 1 });
        using var complete = Write(new WorkbookSheet("Text", table));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(WidthIn(measured), Is.EqualTo(22));
            Assert.That(WidthIn(complete), Is.EqualTo(42));
        }

        return;

        static double? WidthIn(MemoryStream file)
        {
            using var document = SpreadsheetDocument.Open(file, isEditable: false);
            return document.WorkbookPart!.WorksheetParts.Single().Worksheet!.Descendants<Column>().Single().Width?.Value;
        }
    }

    [Test]
    public void ManyColumnsOfTextsAreNamedInSeveralEntries()
    {
        const int COLUMN_COUNT = 1_001;
        using var file = Write(Table([..Enumerable.Range(1, COLUMN_COUNT).Select(number => new TableColumn($"c{number}", TableColumnType.TEXT))], [..Enumerable.Repeat("007", COLUMN_COUNT)]));

        using var document = SpreadsheetDocument.Open(file, isEditable: false);
        var entries = document.WorkbookPart!.WorksheetParts.Single().Worksheet!.Descendants<IgnoredError>().Select(entry => entry.SequenceOfReferences?.InnerText).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(document), Is.Empty);
            Assert.That(entries, Has.Count.EqualTo(2));
            Assert.That(entries[0], Does.StartWith("A2:A2 B2:B2 "));
            Assert.That(entries[1], Is.EqualTo("ALM2:ALM2"));
        }
    }

    [TestCase("2026", new[] { "A1:B1", "B2:B2" })]
    [TestCase("Jahr", new[] { "B2:B2" })]
    public void ANumberAsTheNameOfAColumnIsNoMistake(string name, string[] expectedRanges)
    {
        using var file = Write(Table([new(name, TableColumnType.NUMBER), new("ID", TableColumnType.TEXT)], ["1", "007"]));

        using var document = SpreadsheetDocument.Open(file, isEditable: false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(document), Is.Empty);
            Assert.That(document.WorkbookPart!.WorksheetParts.Single().Worksheet!.Descendants<IgnoredError>().Single().SequenceOfReferences?.InnerText, Is.EqualTo(string.Join(' ', expectedRanges)));
        }
    }

    private static TableData Table(IReadOnlyList<TableColumn> columns, params IReadOnlyList<string>[] rows) => new(columns, rows);

    private static FormulaResult Result(int row, int column, string formula, SpreadsheetCell value) => new(new(row, column), formula, value);

    private static MemoryStream Write(TableData table, string description = "") => Write(ComputedTable.WithoutFormulas(table), description: description);

    private static MemoryStream Write(ComputedTable table, string sheetName = "Blatt <1> & 日本", string description = "")
    {
        var file = new MemoryStream();
        WorkbookWriter.Write(file, table, sheetName, description, CREATED, CancellationToken.None);
        file.Position = 0;
        return file;
    }

    private static MemoryStream Write(params IReadOnlyList<WorkbookSheet> sheets)
    {
        var file = new MemoryStream();
        WorkbookWriter.Write(file, sheets, string.Empty, CREATED, CancellationToken.None);
        file.Position = 0;
        return file;
    }

    private static Worksheet SheetOf(WorkbookPart workbook, Sheet sheet) => ((WorksheetPart)workbook.GetPartById(sheet.Id!.Value!)).Worksheet!;

    private static List<Row> RowsOf(SpreadsheetDocument document) => [..document.WorkbookPart!.WorksheetParts.Single().Worksheet!.Descendants<Row>()];

    private static CellFormat FormatOf(Stylesheet stylesheet, Cell cell) => stylesheet.CellFormats!.Elements<CellFormat>().ElementAt((int)(cell.StyleIndex?.Value ?? 0));

    private static TableNumberFormat FormatOf(string text) => TableNumberFormat.TryRead(text, out var format) ? format : throw new AssertionException($"The format '{text}' is unknown.");

    /// <summary>
    /// The number format of a cell; null when it has none of its own.
    /// </summary>
    private static string? CodeOf(Stylesheet stylesheet, Cell cell) => stylesheet.NumberingFormats!.Elements<NumberingFormat>().SingleOrDefault(format => format.NumberFormatId?.Value == FormatOf(stylesheet, cell).NumberFormatId?.Value)?.FormatCode?.Value;

    private static bool IsBold(Stylesheet stylesheet, Cell cell) => stylesheet.Fonts!.Elements<Font>().ElementAt((int)FormatOf(stylesheet, cell).FontId!.Value).Bold is not null;

    private static List<string> ValidationErrorsOf(SpreadsheetDocument document) => [..new OpenXmlValidator(FileFormatVersions.Office2019).Validate(document).Select(error => $"{error.Path?.XPath}: {error.Description}")];
}