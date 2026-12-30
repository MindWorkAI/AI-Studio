using AIStudio.Tools.Tables;

namespace AIStudio.Tests.Tools.Tables;

/// <summary>
/// Checks which cells an Excel file can hold as they are.
/// </summary>
[TestFixture]
public sealed class WorkbookCellsTests
{
    [TestCase(1_048_575, 16_384, true)]
    [TestCase(1_048_576, 1, false, Description = "The header needs a row as well.")]
    [TestCase(1, 16_385, false)]
    public void ASheetHasRoomForSoManyRowsAndColumns(int rowCount, int columnCount, bool expected) => Assert.That(WorkbookCells.HasRoomFor(rowCount, columnCount), Is.EqualTo(expected));

    [TestCase("0")]
    [TestCase("0.000")]
    [TestCase("-12.5")]
    [TestCase("123456789012345")]
    [TestCase("-0.00123456789012345", Description = "The zeros at the beginning are no digits Excel has to keep.")]
    [TestCase("12345678901234500000", Description = "Nor are those at the end.")]
    [TestCase("9.99999999999999E+307")]
    [TestCase("2.23E-308")]
    [TestCase("0E+999")]
    [TestCase("")]
    public void ANumberWhichExcelKeepsIsFine(string cell) => Assert.That(WorkbookCells.Check(TableColumnType.NUMBER, cell), Is.EqualTo(TableCellIssue.NONE));

    [TestCase("1234567890123456")]
    [TestCase("33.333333333333336")]
    [TestCase("-1.234567890123456E-5")]
    public void ANumberWithTooManyDigitsWouldChange(string cell) => Assert.That(WorkbookCells.Check(TableColumnType.NUMBER, cell), Is.EqualTo(TableCellIssue.TOO_MANY_DIGITS));

    [TestCase("1E+308")]
    [TestCase("-1E+308")]
    [TestCase("1E+999")]
    [TestCase("1E-308")]
    [TestCase("-1E-999")]
    public void ANumberOutOfRangeWouldBreakTheFileOrBecomeZero(string cell) => Assert.That(WorkbookCells.Check(TableColumnType.NUMBER, cell), Is.EqualTo(TableCellIssue.NUMBER_OUT_OF_RANGE));

    [TestCase("1900-02-28", TableCellIssue.DATE_TOO_EARLY)]
    [TestCase("0001-01-01", TableCellIssue.DATE_TOO_EARLY)]
    [TestCase("1900-03-01", TableCellIssue.NONE)]
    [TestCase("9999-12-31", TableCellIssue.NONE)]
    [TestCase("", TableCellIssue.NONE)]
    public void OnlyDaysWhichEverySpreadsheetCountsAlikeAreDates(string cell, object expected) => Assert.That(WorkbookCells.Check(TableColumnType.DATE, cell), Is.EqualTo(expected));

    [TestCase("1900-03-01", 61)]
    [TestCase("2026-12-25", 46381)]
    [TestCase("9999-12-31", 2958465)]
    public void ADayHasTheNumberExcelGivesIt(string cell, int expected) => Assert.That(WorkbookCells.DayNumberOf(cell), Is.EqualTo(expected));

    [Test]
    public void ATextFillsACellUpToItsLimit()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(WorkbookCells.Check(TableColumnType.TEXT, new string('日', 32_767)), Is.EqualTo(TableCellIssue.NONE));
            Assert.That(WorkbookCells.Check(TableColumnType.TEXT, new string('日', 32_768)), Is.EqualTo(TableCellIssue.TEXT_TOO_LONG));
            Assert.That(WorkbookCells.Check(TableColumnType.TEXT, "1234567890123456"), Is.EqualTo(TableCellIssue.NONE), "As a text, an ID keeps every digit.");
        }
    }

    [TestCase(0, "A")]
    [TestCase(25, "Z")]
    [TestCase(26, "AA")]
    [TestCase(701, "ZZ")]
    [TestCase(702, "AAA")]
    [TestCase(16_383, "XFD")]
    public void AColumnHasTheNameExcelGivesIt(int index, string expected) => Assert.That(WorkbookCells.ColumnNameOf(index), Is.EqualTo(expected));

    [Test]
    public void AFormulaIsCheckedOnlyOnceItIsComputed() => Assert.That(WorkbookCells.Check(TableColumnType.DATE, "=A2+1"), Is.EqualTo(TableCellIssue.NONE));
}