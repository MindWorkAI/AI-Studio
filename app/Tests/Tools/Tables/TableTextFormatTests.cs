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

    private static TableData Table(IReadOnlyList<TableColumn> columns, params IReadOnlyList<string>[] rows) => new(columns, rows);
}