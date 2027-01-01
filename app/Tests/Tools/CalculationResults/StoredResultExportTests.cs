using System.Text;

using AIStudio.Tools;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Tables;
using AIStudio.Tools.ToolCallingSystem;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Validation;

using TableColumn = AIStudio.Tools.Tables.TableColumn;

namespace AIStudio.Tests.Tools.CalculationResults;

/// <summary>
/// Checks the files into which the user exports a stored result: that they hold every value, and that no value, not even
/// one which somebody put into an imported chat, breaks a file or becomes a formula.
/// </summary>
[TestFixture]
public sealed class StoredResultExportTests
{
    private const string ENGLISH = "en-US";

    private const string GERMAN = "de-DE";

    private readonly TemporaryResultPlace place = new();

    private string targetDirectory = string.Empty;

    [SetUp]
    public void CreateTargetDirectory() => this.targetDirectory = Directory.CreateTempSubdirectory("stored-result-export-").FullName;

    [TearDown]
    public void DeleteFiles()
    {
        this.place.Dispose();
        Directory.Delete(this.targetDirectory, true);
    }

    [Test]
    public async Task AMatrixHasASheetForItsDecimalsAndOneForItsExactValues()
    {
        var result = await this.AddAsync(CalculationResultKind.MATRIX, 2, Row(["1/3", "-2"], ["0.333333333333333", "-2"]), Row(["sqrt(2)", "10^400"], ["1.41421356237310", "1e+400"]));

        using var document = await this.ExportWorkbookAsync(result);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(SheetNamesOf(document), Is.EqualTo(new[] { "Decimal numbers", "Exact values" }));
            Assert.That(CellsOf(document, 0), Is.EqualTo(new[] { "A1 text 1", "B1 text 2", "A2 number 0.333333333333333", "B2 number -2", "A3 number 1.41421356237310", "B3 text 1e+400" }), "Excel knows no number as large as the last one.");
            Assert.That(CellsOf(document, 1), Is.EqualTo(new[] { "A1 text 1", "B1 text 2", "A2 text 1/3", "B2 text -2", "A3 text sqrt(2)", "B3 text 10^400" }));
        }
    }

    [Test]
    public async Task AResultWithOneFormOfItsValuesHasOneSheet()
    {
        var numerical = await this.AddAsync(CalculationResultKind.VECTOR, 1, Row(null, ["1.5"]), Row(null, ["1e-320"]));
        var symbolic = await this.AddAsync(CalculationResultKind.VECTOR, 1, Row(["x/2"], null), Row(["12345678901234567890"], null));

        using var numericalDocument = await this.ExportWorkbookAsync(numerical);
        using var symbolicDocument = await this.ExportWorkbookAsync(symbolic);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(SheetNamesOf(numericalDocument), Is.EqualTo(new[] { "result" }), "The name of the file.");
            Assert.That(CellsOf(numericalDocument, 0), Is.EqualTo(new[] { "A1 text Value", "A2 number 1.5", "A3 text 1e-320" }), "Excel would show the last one as 0.");
            Assert.That(CellsOf(symbolicDocument, 0), Is.EqualTo(new[] { "A1 text Value", "A2 text x/2", "A3 text 12345678901234567890" }), "Excel would replace the last digits of a number by zeros.");
        }
    }

    [Test]
    public async Task ComplexNumbersGetTwoColumns()
    {
        var result = await this.AddAsync(CalculationResultKind.MATRIX, 2, Row(["1", "2"], ["1", "2"]), Row(["1/2 - 9/4*i", "i"], ["0.5 - 2.25i", "1i"]), Row(["-i", "x"], ["-1.5e-3i", "3"]));

        using var document = await this.ExportWorkbookAsync(result);
        var text = await this.ExportTextAsync(result, GERMAN);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CellsOf(document, 0), Is.EqualTo(new[]
            {
                "A1 text 1 (real part)", "B1 text 1 (imaginary part)", "C1 text 2 (real part)", "D1 text 2 (imaginary part)",
                "A2 number 1", "B2 number 0", "C2 number 2", "D2 number 0",
                "A3 number 0.5", "B3 number -2.25", "C3 number 0", "D3 number 1",
                "A4 number 0", "B4 number -1.5e-3", "C4 number 3", "D4 number 0",
            }));
            Assert.That(CellsOf(document, 1).Take(4), Is.EqualTo(new[] { "A1 text 1", "B1 text 2", "A2 text 1", "B2 text 2" }), "The exact values stay in one column.");
            Assert.That(text, Is.EqualTo("1 (real part);1 (imaginary part);2 (real part);2 (imaginary part)\r\n1;0;2;0\r\n0,5;-2,25;0;1\r\n0;-1,5e-3;3;0\r\n"));
        }
    }

    [Test]
    public async Task ATableKeepsTheNamesAndTheTypesOfItsColumns()
    {
        var result = await this.AddTableAsync();

        using var document = await this.ExportWorkbookAsync(result);
        var english = await this.ExportTextAsync(result, ENGLISH);
        var german = await this.ExportTextAsync(result, GERMAN);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CellsOf(document, 0), Is.EqualTo(new[] { "A1 text Fällig", "B1 text Saldo", "C1 text Bezahlt", "D1 text Notiz", "A2 number 46418", "B2 number -900.5", "C2 boolean 1", "D2 text =1+1", "A3 text 1899-12-31", "D3 text ä;ß" }), "Spreadsheets disagree about the days before March 1900.");
            Assert.That(english, Is.EqualTo("Fällig,Saldo,Bezahlt,Notiz\r\n2027-01-31,-900.5,true,'=1+1\r\n1899-12-31,,,ä;ß\r\n"));
            Assert.That(german, Is.EqualTo("Fällig;Saldo;Bezahlt;Notiz\r\n2027-01-31;-900,5;true;'=1+1\r\n1899-12-31;;;\"ä;ß\"\r\n"));
        }
    }

    [Test]
    public async Task AnAmountOfMoneyLooksLikeOneInAnExcelFileAndKeepsItsDigitsInACsvFile()
    {
        var euro = TableNumberFormat.TryRead("#,##0.00 €", out var format) ? format : throw new AssertionException("The format is unknown.");
        IReadOnlyList<TableColumn> columns = [new("Nr.", TableColumnType.NUMBER), new("Saldo", TableColumnType.NUMBER, euro)];
        var result = await this.place.AddAsync(NewCalculationResult.OfTable("call-1", "finance", "amortize", "schedule", columns, 2, SymbolicVerification.PASSED, [["1", "1234.5678"], ["2", null]]));

        using var document = await this.ExportWorkbookAsync(result);
        var text = await this.ExportTextAsync(result, GERMAN);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CellsOf(document, 0), Is.EqualTo(new[] { "A1 text Nr.", "B1 text Saldo", "A2 number 1", "B2 number 1234.5678", "A3 number 2" }));
            Assert.That(FormatCodeOf(document, "A2"), Is.Null);
            Assert.That(FormatCodeOf(document, "B2"), Is.EqualTo("#,##0.00\" €\""));
            Assert.That(text, Is.EqualTo("Nr.;Saldo\r\n1;1234,5678\r\n2;\r\n"));
        }
    }

    [Test]
    public async Task WhatSomebodyPutIntoAnImportedChatStaysAText()
    {
        var longestText = new string('x', CalculationResultLimits.MAX_TEXT_LENGTH);
        var result = await this.AddAsync(CalculationResultKind.MATRIX, 2, Row(["1", "2"], ["=1+cmd()", " =A1"]), Row(["3\u0001", longestText], [null, null]));

        using var document = await this.ExportWorkbookAsync(result);
        var text = await this.ExportTextAsync(result, ENGLISH);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CellsOf(document, 0).Skip(2), Is.EqualTo(new[] { "A2 text =1+cmd()", "B2 text  =A1", "A3 text 3", $"B3 text {longestText}" }));
            Assert.That(text, Is.EqualTo($"1,2\r\n'=1+cmd(), =A1\r\n3,{longestText}\r\n"), "Behind a space, no spreadsheet looks for a formula, see CsvWriter.");
        }
    }

    [Test]
    public async Task ACsvFileBeginsWithTheMarkByWhichExcelReadsUmlauts()
    {
        var path = await this.ExportAsync(await this.AddTableAsync(), FileExportFormat.CSV, GERMAN);
        Assert.That((await File.ReadAllBytesAsync(path))[..3], Is.EqualTo(Encoding.UTF8.GetPreamble()));
    }

    [Test]
    public async Task AFileWhichExistsIsWrittenOver()
    {
        var path = Path.Join(this.targetDirectory, "result.csv");
        await File.WriteAllTextAsync(path, new string('x', 10_000));

        Assert.That(await this.ExportTextAsync(await this.AddAsync(CalculationResultKind.VECTOR, 1, Row(null, ["1.5"])), ENGLISH), Is.EqualTo("Value\r\n1.5\r\n"));
    }

    [Test]
    public async Task AnExportWhichFailsLeavesTheFileAsItWas()
    {
        var path = Path.Join(this.targetDirectory, "result.csv");
        await File.WriteAllTextAsync(path, "before");
        var result = await this.AddAsync(CalculationResultKind.VECTOR, 1, Row(null, ["1.5"]), Row(null, ["2.5"]));
        var lines = await File.ReadAllLinesAsync(this.place.PathOf(result.Id));
        await File.WriteAllLinesAsync(this.place.PathOf(result.Id), lines[..^3]);

        Assert.That(async () => await this.ExportAsync(result, FileExportFormat.CSV, ENGLISH), Throws.TypeOf<CalculationResultException>());
        Assert.That(await File.ReadAllTextAsync(path), Is.EqualTo("before"));
    }

    [Test]
    public void ACellOfAnExcelFileHoldsEveryText() => Assert.That(CalculationResultLimits.MAX_TEXT_LENGTH, Is.LessThanOrEqualTo(WorkbookCells.MAX_CHARACTERS), "Otherwise, StoredResultRows has to shorten a text, or Excel calls the file damaged.");

    [Test]
    public void OnlyAnExcelFileHasALimit()
    {
        var header = new CalculationResultHeader { Kind = CalculationResultKind.MATRIX, RowCount = 1_048_575, ColumnCount = 10_000 };
        var content = new StoredResultContent(this.place.Store, new(), header, HasBothForms: false, HasComplexNumbers: false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(content.FitsIntoWorkbook, Is.True);
            Assert.That((content with { HasComplexNumbers = true }).FitsIntoWorkbook, Is.False, "20,000 columns.");
            Assert.That((content with { Header = header with { RowCount = 1_048_576 } }).FitsIntoWorkbook, Is.False, "The header needs a row as well.");
        }
    }

    private static CalculationResultRow Row(List<string?>? exact, List<string?>? decimals) => new() { Exact = exact, Decimals = decimals };

    private Task<StoredCalculationResult> AddAsync(CalculationResultKind kind, int columnCount, params CalculationResultRow[] rows) =>
        this.place.AddAsync(new("call-1", ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID, "inverse", "inverse", kind, rows.Length, columnCount, null, null, SymbolicVerification.PROVED, rows));

    private Task<StoredCalculationResult> AddTableAsync()
    {
        IReadOnlyList<TableColumn> columns = [new("Fällig", TableColumnType.DATE), new("Saldo", TableColumnType.NUMBER), new("Bezahlt", TableColumnType.BOOLEAN), new("Notiz", TableColumnType.TEXT)];
        return this.place.AddAsync(NewCalculationResult.OfTable("call-1", "finance", "amortize", "schedule", columns, 2, SymbolicVerification.PASSED, [["2027-01-31", "-900.5", "true", "=1+1"], ["1899-12-31", null, null, "ä;ß"]]));
    }

    private async Task<string> ExportAsync(StoredCalculationResult result, FileExportFormat format, string ietfTag)
    {
        var path = Path.Join(this.targetDirectory, $"result{format.FileExtension}");
        Assert.That(await StoredResultExport.WriteAsync(this.place.Store, result, format, path, ietfTag, CancellationToken.None), Is.True);
        return path;
    }

    private async Task<string> ExportTextAsync(StoredCalculationResult result, string ietfTag) => await File.ReadAllTextAsync(await this.ExportAsync(result, FileExportFormat.CSV, ietfTag));

    /// <summary>
    /// Exports a result as an Excel file, which has to follow the format.
    /// </summary>
    private async Task<SpreadsheetDocument> ExportWorkbookAsync(StoredCalculationResult result)
    {
        var file = new MemoryStream(await File.ReadAllBytesAsync(await this.ExportAsync(result, FileExportFormat.MICROSOFT_EXCEL, ENGLISH)));
        var document = SpreadsheetDocument.Open(file, isEditable: false);
        Assert.That(new OpenXmlValidator(FileFormatVersions.Office2019).Validate(document).Select(error => $"{error.Path?.XPath}: {error.Description}"), Is.Empty);
        return document;
    }

    private static List<string?> SheetNamesOf(SpreadsheetDocument document) => [..document.WorkbookPart!.Workbook!.Sheets!.Elements<Sheet>().Select(sheet => sheet.Name?.Value)];

    /// <summary>
    /// The cells of a sheet, each with its place, its type, and its content.
    /// </summary>
    private static List<string> CellsOf(SpreadsheetDocument document, int sheetIndex)
    {
        var workbook = document.WorkbookPart!;
        var sheet = workbook.Workbook!.Sheets!.Elements<Sheet>().ElementAt(sheetIndex);
        var cells = ((WorksheetPart)workbook.GetPartById(sheet.Id!.Value!)).Worksheet!.Descendants<Cell>();
        return [..cells.Select(cell => $"{cell.CellReference} {TypeOf(cell)} {cell.InnerText}")];
    }

    /// <summary>
    /// The number format of a cell on the first sheet, or null when it has none of its own.
    /// </summary>
    private static string? FormatCodeOf(SpreadsheetDocument document, string reference)
    {
        var workbook = document.WorkbookPart!;
        var sheet = workbook.Workbook!.Sheets!.Elements<Sheet>().First();
        var cell = ((WorksheetPart)workbook.GetPartById(sheet.Id!.Value!)).Worksheet!.Descendants<Cell>().Single(cell => cell.CellReference == reference);
        var styles = workbook.WorkbookStylesPart!.Stylesheet!;
        var formatId = styles.CellFormats!.Elements<CellFormat>().ElementAt((int)(cell.StyleIndex?.Value ?? 0)).NumberFormatId;
        return styles.NumberingFormats?.Elements<NumberingFormat>().FirstOrDefault(format => format.NumberFormatId?.Value == formatId?.Value)?.FormatCode?.Value;
    }

    private static string TypeOf(Cell cell) => cell.DataType?.InnerText switch
    {
        "inlineStr" => "text",
        "b" => "boolean",
        _ => "number",
    };
}