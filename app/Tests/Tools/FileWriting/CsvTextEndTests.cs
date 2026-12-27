using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Tables;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks that rows added to a CSV or TSV file begin on a line of their own and never compute as a formula.
/// </summary>
[TestFixture]
public sealed class CsvTextEndTests
{
    [TestCase("", "=1+1\n", "'=1+1\n")]
    [TestCase("a;b\n", "c;d\n", "c;d\n")]
    [TestCase("a;b\r\n", "=1+1;d\n", "'=1+1;d\n")]
    [TestCase("a;b", "c;d\n", "\nc;d\n", Description = "The new row would otherwise go on with the last one.")]
    [TestCase("a;\"b", "c\";=1+1\n", "\nc\";'=1+1\n", Description = "The quoted field goes on, and the quote which closes it stands in the new rows.")]
    [TestCase("\"b\n", "=1+1\";2\n", "=1+1\";2\n", Description = "The formula stands inside of the quoted field, so nothing computes it.")]
    [TestCase("a;\"b\n", "=1+1\";2\n", "'=1+1\";2\n", Description = "Split at commas, the quote stands in the middle of a field and opens nothing.")]
    [TestCase("\"a\n", "- b\n- c\"\n", "- b\n- c\"\n", Description = "A list inside of a field stays as it is.")]
    [TestCase("a;\"b\"\"", "\";=1+1", "\n\";'=1+1", Description = "A doubled quote closes no field.")]
    [TestCase("a;\"b\"", "=1+1", "\n'=1+1")]
    [TestCase("\uFEFF\"a", "b\";=1+1", "\nb\";'=1+1", Description = "The byte order mark belongs to no field.")]
    [TestCase("\uFEFF", "=1+1", "'=1+1")]
    [TestCase("x;\"a,\"b\n", "c\",=1+1\n", "c\",'=1+1\n", Description = "Each separator reads the text in its own way.")]
    public void RowsFollowATextAsASpreadsheetReadsBoth(string existing, string rows, string expected)
    {
        var atOnce = new CsvTextEnd();
        atOnce.Read(existing);

        var characterByCharacter = new CsvTextEnd();
        for (var index = 0; index < existing.Length; index++)
            characterByCharacter.Read(existing.AsSpan(index, 1));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(atOnce.Continue(rows), Is.EqualTo(expected));
            Assert.That(characterByCharacter.Continue(rows), Is.EqualTo(expected), "The pieces of a file end anywhere.");
        }
    }

    [TestCase("", "-5,x\r\n")]
    [TestCase("a,b\r\n", "-5,x\r\n")]
    [TestCase("a,b", "\r\n-5,x\r\n", Description = "The line break is the one of the file.")]
    public void TheNumberAtTheBeginningOfARowOfATableStaysANumber(string existing, string expected)
    {
        var end = new CsvTextEnd();
        end.Read(existing);

        Assert.That(end.Continue(new TableText("-5,x\r\n", new HashSet<int> { 0 }), "\r\n"), Is.EqualTo(expected));
    }

    [TestCase("a;b\n", false, false)]
    [TestCase("a;\"b\n", true, false)]
    [TestCase("\"a;b\n", true, true)]
    [TestCase("\"a\";b", false, false)]
    public void ATextTellsForEachSeparatorWhetherItEndsWithinAField(string text, bool withSemicolons, bool withCommas)
    {
        var end = new CsvTextEnd();
        end.Read(text);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(end.IsWithinQuotes(';'), Is.EqualTo(withSemicolons));
            Assert.That(end.IsWithinQuotes(','), Is.EqualTo(withCommas));
        }
    }
}