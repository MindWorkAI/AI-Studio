using AIStudio.Tools;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks that the CSV files of AI Studio never make a spreadsheet compute a formula.
/// </summary>
/// <remarks>
/// Excel and LibreOffice Calc compute a field which starts with =, +, -, @, a tab, or a carriage return, and a
/// formula can fetch content from the web or open links. The fields of our CSV files come from AI answers and file
/// names, and a processed document can steer an answer by a prompt injection. A guard in front of such a field makes
/// the spreadsheet show it as text.
/// </remarks>
[TestFixture]
public sealed class CsvWriterTests
{
    [TestCase("=1+1")]
    [TestCase("+1+1")]
    [TestCase("-1+1")]
    [TestCase("@SUM(A1:A2)")]
    [TestCase("\t=1+1")]
    [TestCase("\r=1+1")]
    [TestCase("=HYPERLINK(\"https://example.org\")")]
    [TestCase("-2+3+cmd|' /C calc'!A0")]
    [TestCase("+49 30 1234567", Description = "A phone number is no number to a spreadsheet, but a formula.")]
    [TestCase("=", Description = "A single character which starts a formula is guarded as well.")]
    public void AFieldWhichStartsLikeAFormulaGetsTheGuard(string text)
    {
        var row = CsvWriter.ToRow(';', text);

        Assert.That(row.TrimStart('"'), Does.StartWith($"'{text[0]}"), "Quoted or not, the field has to start with the guard.");
    }

    [TestCase("-5")]
    [TestCase("+3")]
    [TestCase("-1.5")]
    [TestCase("-1,5")]
    public void ANumberWithASignStaysANumber(string number) => Assert.That(CsvWriter.ToRow(';', number), Is.EqualTo(number), "A number is no formula, and it has to remain a number in the spreadsheet.");

    [TestCase("Revenue")]
    [TestCase("'Revenue")]
    [TestCase("1+1")]
    [TestCase("e-mail")]
    public void ATextWhichStartsOtherwiseStaysAsItIs(string text) => Assert.That(CsvWriter.ToRow(';', text), Is.EqualTo(text));

    [Test]
    public void TextOfManyScriptsStaysAsItIs()
    {
        var text = "ä ß € é ø ş ł ж 日本 한 a" + (char)0x0308;

        Assert.That(CsvWriter.ToRow(';', text), Is.EqualTo(text));
    }

    [Test]
    public void AFormulaWithTextOfManyScriptsGetsTheGuard()
    {
        var text = "=ä ß € é ø ş ł ж 日本 한 a" + (char)0x0308;

        Assert.That(CsvWriter.ToRow(';', text), Is.EqualTo("'" + text));
    }

    [TestCase("=1+1")]
    [TestCase("'=1+1", Description = "A text which itself starts with an apostrophe in front of a formula keeps its apostrophe.")]
    [TestCase("''=1+1")]
    [TestCase("'Revenue")]
    [TestCase("'-5")]
    [TestCase("=")]
    [TestCase("'")]
    [TestCase("-")]
    [TestCase("@")]
    public void TheGuardComesOffAgainAsItWent(string text) => Assert.That(CsvWriter.RemoveFormulaGuard(CsvWriter.ToRow(';', text)), Is.EqualTo(text));

    [TestCase("=1+1")]
    [TestCase("'Revenue")]
    [TestCase("-5")]
    [TestCase("")]
    public void AFieldWithoutGuardComesBackUnchanged(string field) => Assert.That(CsvWriter.RemoveFormulaGuard(field), Is.EqualTo(field), "Files written before the guard existed must stay readable.");
}