using AIStudio.Tools.Rust;
using AIStudio.Tools.Tables;

namespace AIStudio.Tests.Tools.Tables;

/// <summary>
/// Checks how a table becomes the text of a CSV or TSV file: readable by the spreadsheets of its language, and without a
/// formula, wherever one splits the file.
/// </summary>
[TestFixture]
public sealed class TableTextFormatTests
{
    private const string SCRIPTS = "ä ß € é ø ş ł ж 日本 한 😀";

    [TestCase(false, "de-DE", ';', ',')]
    [TestCase(false, "en-US", ',', '.')]
    [TestCase(false, "", ',', '.', Description = "Without a language, the numbers are those of US English.")]
    [TestCase(true, "de-DE", '\t', ',')]
    [TestCase(true, "en-US", '\t', '.')]
    public void ANewFileFitsTheSpreadsheetsOfTheLanguage(bool isTabSeparated, string ietfTag, char separator, char decimalMark) => Assert.That(TableTextFormat.ForNewFile(isTabSeparated, ietfTag), Is.EqualTo(new TableTextFormat(separator, decimalMark, "\r\n")));

    [TestCase(';', "en-US", ',')]
    [TestCase(',', "de-DE", '.')]
    [TestCase('\t', "de-DE", ',')]
    [TestCase('\t', "en-US", '.')]
    public void TheDecimalMarkOfAnExistingFileFitsItsSeparator(char separator, string ietfTag, char decimalMark) => Assert.That(TableTextFormat.Of(separator, "\n", ietfTag), Is.EqualTo(new TableTextFormat(separator, decimalMark, "\n")));

    [Test]
    public void EveryCellKeepsItsTextAndItsType()
    {
        var table = Table(
            [new("Artikel", TableColumnType.TEXT), new("Preis; netto", TableColumnType.NUMBER), new("Ab", TableColumnType.DATE), new("Lieferbar", TableColumnType.BOOLEAN)],
            [SCRIPTS, "-3.5", "2026-12-25", "true"],
            ["Zeile 1\nZeile \"2\"", "1.5E-10", "", "false"],
            ["007", "", "", ""]);

        var text = TableTextFormat.ForNewFile(isTabSeparated: false, "de-DE").Write(table, withHeader: true);

        Assert.That(text.Guarded, Is.EqualTo($"Artikel;\"Preis; netto\";Ab;Lieferbar\r\n{SCRIPTS};-3,5;2026-12-25;true\r\n\"Zeile 1\nZeile \"\"2\"\"\";1,5E-10;;false\r\n007;;;\r\n"));
    }

    [Test]
    public void RowsForAnExistingFileComeWithoutTheHeader()
    {
        var table = Table([new("Wert", TableColumnType.NUMBER)], ["1.5"], ["2"]);

        Assert.That(new TableTextFormat(',', '.', "\n").Write(table, withHeader: false).Guarded, Is.EqualTo("1.5\n2\n"));
    }

    [TestCase(';', "-5,5;Verlust")]
    [TestCase(',', "-5.5,Verlust")]
    [TestCase('\t', "-5,5\tVerlust")]
    public void ANegativeNumberAtTheBeginningOfARowStaysANumber(char separator, string expected)
    {
        var table = Table([new("Betrag", TableColumnType.NUMBER), new("Art", TableColumnType.TEXT)], ["-5.5", "Verlust"]);

        Assert.That(TableTextFormat.Of(separator, "\n", "de-DE").Write(table, withHeader: false).Guarded, Is.EqualTo($"{expected}\n"));
    }

    [TestCase(',', "5+cmd|' /C calc'!A0", "-12,'5+cmd|' /C calc'!A0")]
    [TestCase('\t', " +cmd|' /C calc'!A0", "-12\t' +cmd|' /C calc'!A0")]
    [TestCase('\t', "+A1", "-12\t'+A1", Description = "One guard is enough.")]
    [TestCase(';', "5+A1", "-12;5+A1", Description = "A semicolon connects both nowhere.")]
    [TestCase(',', "5+5", "-12,5+5", Description = "Without a letter, nothing is reached.")]
    [TestCase(',', "Müller-Lüdenscheidt", "-12,Müller-Lüdenscheidt")]
    public void ATextBehindANegativeNumberNeverBecomesAPartOfAFormula(char separator, string cell, string expected)
    {
        var table = Table([new("Betrag", TableColumnType.NUMBER), new("Art", TableColumnType.TEXT)], ["-12", cell]);

        Assert.That(TableTextFormat.Of(separator, "\n", "de-DE").Write(table, withHeader: false).Guarded, Is.EqualTo($"{expected}\n"));
    }

    [Test]
    public void AnEmptyCellBehindANumberSeparatesNothingBetweenTabs()
    {
        var table = Table([new("Betrag", TableColumnType.NUMBER), new("Datum", TableColumnType.DATE), new("Art", TableColumnType.TEXT)], ["-12", "", " +A1"]);

        Assert.That(TableTextFormat.Of('\t', "\n", "de-DE").Write(table, withHeader: false).Guarded, Is.EqualTo("-12\t\t' +A1\n"));
    }

    [Test]
    public void AnEmptyCellAtTheBeginningOfARowStaysEmpty()
    {
        var table = Table([new(string.Empty, TableColumnType.TEXT), new("Betrag", TableColumnType.NUMBER), new("Art", TableColumnType.TEXT)], ["", "-5.5", "Verlust"], ["", "", "Gewinn"], ["", "", ""], ["", "", "=1+1"]);

        Assert.That(TableTextFormat.Of('\t', "\n", "de-DE").Write(table, withHeader: true).Guarded, Is.EqualTo("\tBetrag\tArt\n\t-5,5\tVerlust\n\t\tGewinn\n\t\t\n\t\t'=1+1\n"));
    }

    [TestCase("=1+1", "'=1+1")]
    [TestCase("@SUM(A1:A2)", "'@SUM(A1:A2)")]
    [TestCase("+49 30 1234", "'+49 30 1234")]
    [TestCase("-5", "-5")]
    public void ATextWhichStartsLikeAFormulaIsShownAsText(string cell, string expected)
    {
        var table = Table([new("Nr.", TableColumnType.TEXT), new("Text", TableColumnType.TEXT)], ["1", cell]);

        Assert.That(TableTextFormat.Of(';', "\n", "de-DE").Write(table, withHeader: false).Guarded, Is.EqualTo($"1;{expected}\n"));
    }

    [TestCase("de-DE", "Posten;Anteil;Ab;Urteil\n'=B2;-0,3;2026-12-25;'=hoch\n;;;true\n")]
    [TestCase("en-US", "Posten,Anteil,Ab,Urteil\n'=B2,-0.3,2026-12-25,'=hoch\n,,,true\n")]
    public void AFormulaLeavesItsResult(string ietfTag, string expected)
    {
        var table = new TableData(
            [new("Posten", TableColumnType.TEXT), new("Anteil", TableColumnType.NUMBER), new("Ab", TableColumnType.DATE), new("Urteil", TableColumnType.FORMULA)],
            [["=B2", "=-(0.1+0.2)", "=DATE(2026,12,25)", "=\"=\"&\"hoch\""], ["", "=\"\"", "", "=1=1"]]);
        var computed = new ComputedTable(table,
        [
            new(new(2, 2), "-(0.1+0.2)", SpreadsheetCell.Of(-0.30000000000000004)),
            new(new(2, 3), "DATE(2026,12,25)", SpreadsheetCell.Of(46381)),
            new(new(2, 4), "\"=\"&\"hoch\"", SpreadsheetCell.OfText("=hoch")),
            new(new(3, 2), "\"\"", new(SpreadsheetCellKind.TEXT, Text: string.Empty)),
            new(new(3, 4), "1=1", SpreadsheetCell.Of(true)),
        ], []);

        Assert.That((TableTextFormat.ForNewFile(isTabSeparated: false, ietfTag) with { RowEnd = "\n" }).Write(computed, withHeader: true).Guarded, Is.EqualTo(expected), "A text which looks like a formula is guarded, whether it was written or computed.");
    }

    [Test]
    public void AComputedNumberHasTheDecimalsOfItsFormatAndAWrittenOneItsOwn()
    {
        var table = new TableData(
            [new("Guthaben", TableColumnType.NUMBER, FormatOf("#,##0.00 €")), new("Anteil", TableColumnType.NUMBER, FormatOf("0.0%")), new("Ladung", TableColumnType.NUMBER, FormatOf("0.00E+00")), new("Urteil", TableColumnType.FORMULA, FormatOf("0"))],
            [["=-1234.5", "=1/3", "=1/3", "=\"hoch\""], ["1234.5678", "0.12345", "1.602176634E-19", ""]]);
        var computed = new ComputedTable(table,
        [
            new(new(2, 1), "-1234.5", SpreadsheetCell.Of(-1234.5)),
            new(new(2, 2), "1/3", SpreadsheetCell.Of(1.0 / 3)),
            new(new(2, 3), "1/3", SpreadsheetCell.Of(1.0 / 3)),
            new(new(2, 4), "\"hoch\"", SpreadsheetCell.OfText("hoch")),
        ], []);

        Assert.That(TableTextFormat.Of(';', "\n", "de-DE").Write(computed, withHeader: false).Guarded, Is.EqualTo("-1234,50;0,333;0,333333333333333;hoch\n1234,5678;0,12345;1,602176634E-19;\n"));
    }

    [Test]
    public void ATextBehindAComputedNegativeNumberNeverBecomesAPartOfAFormula()
    {
        var table = new TableData([new("Betrag", TableColumnType.FORMULA), new("Art", TableColumnType.FORMULA)], [["=-12", "=\"5+A1\""]]);
        var computed = new ComputedTable(table, [new(new(2, 1), "-12", SpreadsheetCell.Of(-12)), new(new(2, 2), "\"5+A1\"", SpreadsheetCell.OfText("5+A1"))], []);

        Assert.That(TableTextFormat.Of(',', "\n", "en-US").Write(computed, withHeader: false).Guarded, Is.EqualTo("-12,'5+A1\n"));
    }

    /// <summary>
    /// Read at another separator, a field may begin in one block and end in a later one.
    /// </summary>
    [Test, Combinatorial]
    public void AFileWrittenInBlocksIsTheSameAsOneWrittenAtOnce([Values(',', ';', '\t')] char separator, [Values(1, 40, 1_000_000)] int blockCharacters)
    {
        string[] texts = ["", "a", "=1+1", "x,", "x;", "x\t", "a \"b\" c", "\"", "x;\"y", "two\nlines", "- b\r\n- c", "+A1", "@SUM(A1)", "\t=2", "5+A1", "'=3", "日本"];
        string[] numbers = ["", "-12.5", "3", "-1E-10"];
        var rows = texts.SelectMany(_ => texts, (first, second) => (first, second)).Select(IReadOnlyList<string> (pair, index) => [pair.first, numbers[index % numbers.Length], pair.second]).ToArray();
        var table = Table([new("Text, \"eins\";", TableColumnType.TEXT), new("Wert", TableColumnType.NUMBER), new("=Text", TableColumnType.TEXT)], rows);
        var numbersFirst = Table([new("-1", TableColumnType.NUMBER), new("Text", TableColumnType.TEXT)], [..texts.SelectMany(_ => numbers, IReadOnlyList<string> (text, number) => [number, text])]);
        var format = TableTextFormat.Of(separator, "\r\n", "de-DE");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(WriteFile(format, table, blockCharacters), Is.EqualTo(format.Write(table, withHeader: true).Guarded));
            Assert.That(WriteFile(format, numbersFirst, blockCharacters), Is.EqualTo(format.Write(numbersFirst, withHeader: true).Guarded));
        }
    }

    [Test]
    public void AFileOfATableWithoutRowsHoldsItsHeader() => Assert.That(WriteFile(TableTextFormat.Of(';', "\n", "de-DE"), Table([new("a", TableColumnType.TEXT), new("b", TableColumnType.NUMBER)]), blockCharacters: 1), Is.EqualTo("a;b\n"));

    private static string WriteFile(TableTextFormat format, ITableRows table, int blockCharacters)
    {
        using var writer = new StringWriter();
        format.WriteFile(writer, table, blockCharacters, CancellationToken.None);
        return writer.ToString();
    }

    private static TableNumberFormat FormatOf(string text) => TableNumberFormat.TryRead(text, out var format) ? format : throw new AssertionException($"The format '{text}' is unknown.");

    private static ComputedTable Table(IReadOnlyList<TableColumn> columns, params IReadOnlyList<string>[] rows) => ComputedTable.WithoutFormulas(new(columns, rows));
}