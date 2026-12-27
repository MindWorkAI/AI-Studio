using System.Text;

using AIStudio.Tools.Tables;

namespace AIStudio.Tests.Tools.Tables;

/// <summary>
/// Checks how the header of an existing CSV or TSV file is read, and when it names the columns of new rows.
/// </summary>
[TestFixture]
public sealed class CsvHeaderTests
{
    [TestCase("a;b\r\n1;2\r\n", ';', new[] { "a", "b" }, "\r\n")]
    [TestCase("a;b\n1;2\n", ';', new[] { "a", "b" }, "\n")]
    [TestCase("a;b\r1;2\r", ';', new[] { "a", "b" }, "\r")]
    [TestCase("a;b", ';', new[] { "a", "b" }, null, Description = "The file ends with its header.")]
    [TestCase("a;b\n", ',', new[] { "a;b" }, "\n")]
    [TestCase("a\t\n", '\t', new[] { "a", "" }, "\n")]
    [TestCase("\n1\n", ';', new[] { "" }, "\n")]
    [TestCase("\"Preis; \"\"netto\"\"\nin €\";b\n", ';', new[] { "Preis; \"netto\"\nin €", "b" }, "\n", Description = "Neither separators nor line breaks within quotes end a name.")]
    [TestCase("\"a\"x;b\n", ';', new[] { "ax", "b" }, "\n")]
    [TestCase("\"a;b\n", ';', new[] { "a;b\n" }, null, Description = "The closing quote is missing.")]
    public void AHeaderIsReadAsASpreadsheetReadsIt(string text, char separator, string[] names, string? rowEnd)
    {
        var header = CsvHeader.Read(text, separator);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(header.Names, Is.EqualTo(names));
            Assert.That(header.RowEnd, Is.EqualTo(rowEnd));
            Assert.That(header.Separator, Is.EqualTo(separator));
        }
    }

    [TestCase("Größe;Maß 日本", true)]
    [TestCase(" Größe ;\"Maß 日本\"", true, Description = "Neither spaces nor quotes count.")]
    [TestCase("'Größe;Maß 日本", true, Description = "The apostrophe guards against formulas.")]
    [TestCase("Maß 日本;Größe", false)]
    [TestCase("größe;Maß 日本", false)]
    [TestCase("Größe", false)]
    [TestCase("Größe;Maß 日本;", false)]
    public void TheHeaderHasToNameTheSameColumnsInTheSameOrder(string text, bool expected)
    {
        TableColumn[] columns = [new("Größe", TableColumnType.NUMBER), new("Maß 日本", TableColumnType.TEXT)];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CsvHeader.Read(text, ';').Matches(columns), Is.EqualTo(expected));
            Assert.That(CsvHeader.Read(text.Normalize(NormalizationForm.FormD), ';').Matches(columns), Is.EqualTo(expected), "A file from a Mac may hold a decomposed umlaut.");
        }
    }
}