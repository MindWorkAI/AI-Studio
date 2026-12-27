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

    [TestCase("Formula,Result\r\n=1+1,2\r\n", "Formula,Result\r\n'=1+1,2\r\n")]
    [TestCase("a,=1+1", "a,'=1+1")]
    [TestCase("a;=1+1", "a;'=1+1")]
    [TestCase("a\t=1+1", "a\t'=1+1")]
    [TestCase("a,\"=1+1\"", "a,\"'=1+1\"", Description = "In a quoted field, the guard goes inside the quotes.")]
    [TestCase("a\r=1+1", "a\r'=1+1", Description = "A single CR ends a row as well.")]
    [TestCase("a\r\n@SUM(A1:A2)", "a\r\n'@SUM(A1:A2)")]
    [TestCase("x;\"y,=HYPERLINK(\"\"https://example.org\"\")\"", "x;\"y,'=HYPERLINK(\"\"https://example.org\"\")\"", Description = "What one reading quotes, another one splits at its comma.")]
    [TestCase("-1+1,2", "'-1+1,2")]
    [TestCase("-5,Loss", "'-5,Loss", Description = "Split at semicolons, the row is one field which starts like a formula.")]
    public void AFieldOfAFinishedTextWhichStartsLikeAFormulaGetsTheGuard(string csv, string expected) => Assert.That(CsvWriter.GuardFormulas(csv), Is.EqualTo(expected), "Whichever separator the spreadsheet splits at, no field may start like a formula.");

    [TestCase("Quarter,Revenue\r\nQ1,100\r\n")]
    [TestCase("-5,3\r\n-12.5,45.3\r\n-5,5;3", Description = "Numbers stay numbers, also where a reading sees a row of them as one field.")]
    [TestCase("Temperature;Change\n-5,5;-1,5")]
    [TestCase("-5, 3")]
    [TestCase("-1.5E-10,2e5\r\n-1,5E+10;-2")]
    [TestCase("'=1+1,2", Description = "A field which starts with an apostrophe is text already.")]
    [TestCase("\"a\n=1+1\",2", Description = "A line break inside quotes starts no row.")]
    [TestCase("e-mail,a=b")]
    [TestCase("")]
    public void AFinishedTextWithoutFormulasStaysAsItIs(string csv) => Assert.That(CsvWriter.GuardFormulas(csv), Is.EqualTo(csv));

    [TestCase("a,=1+1\r\n-1+1;2")]
    [TestCase("x;\"y,=HYPERLINK(\"\"https://example.org\"\")\"")]
    [TestCase("\"=a\nb\",-5,Loss")]
    public void AFinishedTextGetsTheGuardOnlyOnce(string csv)
    {
        var guarded = CsvWriter.GuardFormulas(csv);

        Assert.That(CsvWriter.GuardFormulas(guarded), Is.EqualTo(guarded));
    }

    [TestCase("-1.5E-10", "-1.5E-10")]
    [TestCase("+2e5", "+2e5")]
    [TestCase("-1,5E10", "\"-1,5E10\"")]
    [TestCase("-E5", "'-E5")]
    [TestCase("-1E5+A1", "'-1E5+A1")]
    [TestCase("-5E", "'-5E")]
    [TestCase("-5\n", "\"'-5\n\"")]
    public void ANumberWithAnExponentStaysOne(string text, string expected) => Assert.That(CsvWriter.ToRow(',', text), Is.EqualTo(expected));

    [Test]
    public void ACheckedBeginningOfARowGetsNoGuard()
    {
        const string ROWS = "-5,Loss\r\n-5,Loss\r\n-5,=1+1\r\n";

        Assert.That(CsvWriter.GuardFormulas(ROWS, string.Empty, new HashSet<int> { 0, 18 }), Is.EqualTo("-5,Loss\r\n'-5,Loss\r\n-5,'=1+1\r\n"), "Only the beginning itself is checked, not the fields behind it.");
    }

    [Test]
    public void AFinishedTextOfManyScriptsGetsTheGuardOnlyInFrontOfTheFormula()
    {
        var text = "ä ß € é ø ş ł ж 日本 한 a" + (char)0x0308;

        Assert.That(CsvWriter.GuardFormulas($"{text},={text}\r\n"), Is.EqualTo($"{text},'={text}\r\n"));
    }
}