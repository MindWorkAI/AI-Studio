using AIStudio.Tools.Tables;

namespace AIStudio.Tests.Tools.Tables;

/// <summary>
/// Checks which texts of a model may stand in a cell, and in which form they go into the file.
/// </summary>
[TestFixture]
public sealed class TableCellsTests
{
    [TestCase("0", "0")]
    [TestCase("42", "42")]
    [TestCase("-1234.5", "-1234.5")]
    [TestCase("+3.20", "3.20")]
    [TestCase(" 7 ", "7")]
    [TestCase("0.001", "0.001")]
    [TestCase("6.02E+23", "6.02E+23")]
    [TestCase("-1.5e-10", "-1.5e-10")]
    [TestCase("123456789012345678901234567890", "123456789012345678901234567890")]
    [TestCase("", "")]
    [TestCase("  ", "")]
    public void ANumberKeepsEveryDigit(string text, string expectedCell) => AssertCell(TableColumnType.NUMBER, text, expectedCell);

    // The numbers of other countries, IDs, amounts with a unit, digits of other scripts, and what a program computes:
    [TestCase("3,5")]
    [TestCase("1,234.5")]
    [TestCase("1.234.567")]
    [TestCase("1 000")]
    [TestCase("1'000")]
    [TestCase("007")]
    [TestCase("-01")]
    [TestCase("5 €")]
    [TestCase("12 %")]
    [TestCase(".5")]
    [TestCase("5.")]
    [TestCase("--5")]
    [TestCase("0x1F")]
    [TestCase("NaN")]
    [TestCase("Infinity")]
    [TestCase("n/a")]
    [TestCase("'=1+1")]
    [TestCase("٤٢")]
    [TestCase("5\n6")]
    public void AnythingElseIsNoNumber(string text) => AssertRefused(TableColumnType.NUMBER, text, TableCellIssue.NOT_A_NUMBER);

    [TestCase(TableColumnType.NUMBER)]
    [TestCase(TableColumnType.DATE)]
    [TestCase(TableColumnType.BOOLEAN)]
    [TestCase(TableColumnType.FORMULA)]
    public void AFormulaFitsEveryColumnButOneOfTexts(object type)
    {
        const string FORMULA = "=IF(B2=\"Größe 日本\",\n1,2)";
        var columnType = (TableColumnType)type;

        AssertCell(columnType, $" {FORMULA} ", FORMULA);
        AssertRefused(columnType, "=\"\a\"", TableCellIssue.CONTROL_CHARACTER);
        AssertCell(TableColumnType.TEXT, $" {FORMULA} ", $" {FORMULA} ");
    }

    [TestCase("Summe")]
    [TestCase("42")]
    [TestCase("SUM(A2:A3)")]
    public void AnythingElseIsNoFormula(string text) => AssertRefused(TableColumnType.FORMULA, text, TableCellIssue.NOT_A_FORMULA);

    [TestCase("2026-12-25", "2026-12-25")]
    [TestCase(" 2028-02-29 ", "2028-02-29")]
    [TestCase("", "")]
    public void ADateIsADayInOneForm(string text, string expectedCell) => AssertCell(TableColumnType.DATE, text, expectedCell);

    [TestCase("25.12.2026")]
    [TestCase("12/25/2026")]
    [TestCase("2026-12")]
    [TestCase("2026-1-5")]
    [TestCase("2026-02-30")]
    [TestCase("2027-02-29")]
    [TestCase("2026-12-25T10:00")]
    [TestCase("heute")]
    public void AnythingElseIsNoDate(string text) => AssertRefused(TableColumnType.DATE, text, TableCellIssue.NOT_A_DATE);

    [TestCase("true", "true")]
    [TestCase("TRUE", "true")]
    [TestCase(" False ", "false")]
    [TestCase("", "")]
    public void ABooleanIsTrueOrFalse(string text, string expectedCell) => AssertCell(TableColumnType.BOOLEAN, text, expectedCell);

    [TestCase("ja")]
    [TestCase("1")]
    [TestCase("wahr")]
    public void AnythingElseIsNoBoolean(string text) => AssertRefused(TableColumnType.BOOLEAN, text, TableCellIssue.NOT_A_BOOLEAN);

    [TestCase("")]
    [TestCase("  Größe ä ß € é ø ş ł ж 日本 한 😀  ")]
    [TestCase("a\u0308 zerlegt")]
    [TestCase("Zeile 1\nZeile 2\r\nZeile 3\tmit Tab")]
    [TestCase("=1+1")]
    [TestCase("007")]
    [TestCase("true")]
    public void ATextStaysExactlyAsItIs(string text) => AssertCell(TableColumnType.TEXT, text, text);

    [TestCase("a\u0000b")]
    [TestCase("a\u000Bb")]
    [TestCase("\u001B[31mrot")]
    [TestCase("a\uFFFEb")]
    public void ACharacterWhichNoExcelFileCarriesIsRefused(string text) => AssertRefused(TableColumnType.TEXT, text, TableCellIssue.CONTROL_CHARACTER);

    private static void AssertCell(TableColumnType type, string text, string expectedCell)
    {
        var fits = TableCells.TryRead(type, text, out var cell, out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fits, Is.True);
            Assert.That(issue, Is.EqualTo(TableCellIssue.NONE));
            Assert.That(cell, Is.EqualTo(expectedCell));
        }
    }

    private static void AssertRefused(TableColumnType type, string text, TableCellIssue expectedIssue)
    {
        var fits = TableCells.TryRead(type, text, out var cell, out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fits, Is.False);
            Assert.That(issue, Is.EqualTo(expectedIssue));
            Assert.That(cell, Is.Empty);
        }
    }
}