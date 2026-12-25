using System.IO.Compression;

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

        Assert.That(() => WorkbookWriter.Write(file, Table([new("Text", TableColumnType.TEXT)], ["a"]), "Blatt", string.Empty, CREATED, stopped), Throws.InstanceOf<OperationCanceledException>());
    }

    [TestCase(0, "A")]
    [TestCase(25, "Z")]
    [TestCase(26, "AA")]
    [TestCase(701, "ZZ")]
    [TestCase(702, "AAA")]
    [TestCase(16_383, "XFD")]
    public void AColumnHasTheNameExcelGivesIt(int index, string expected) => Assert.That(WorkbookWriter.ColumnNameOf(index), Is.EqualTo(expected));

    [Test]
    public void TheContentTypesComeFirstInTheFile()
    {
        using var file = Write(Table([new("Text", TableColumnType.TEXT)], ["a"]));

        using var archive = new ZipArchive(file, ZipArchiveMode.Read);
        Assert.That(archive.Entries[0].FullName, Is.EqualTo("[Content_Types].xml"), "Some programs recognize the type of the file by its first entry.");
    }

    private static TableData Table(IReadOnlyList<TableColumn> columns, params IReadOnlyList<string>[] rows) => new(columns, rows);

    private static MemoryStream Write(TableData table, string description = "")
    {
        var file = new MemoryStream();
        WorkbookWriter.Write(file, table, "Blatt <1> & 日本", description, CREATED, CancellationToken.None);
        file.Position = 0;
        return file;
    }

    private static List<Row> RowsOf(SpreadsheetDocument document) => [..document.WorkbookPart!.WorksheetParts.Single().Worksheet!.Descendants<Row>()];

    private static CellFormat FormatOf(Stylesheet stylesheet, Cell cell) => stylesheet.CellFormats!.Elements<CellFormat>().ElementAt((int)(cell.StyleIndex?.Value ?? 0));

    private static bool IsBold(Stylesheet stylesheet, Cell cell) => stylesheet.Fonts!.Elements<Font>().ElementAt((int)FormatOf(stylesheet, cell).FontId!.Value).Bold is not null;

    private static List<string> ValidationErrorsOf(SpreadsheetDocument document) => [..new OpenXmlValidator(FileFormatVersions.Office2019).Validate(document).Select(error => $"{error.Path?.XPath}: {error.Description}")];
}