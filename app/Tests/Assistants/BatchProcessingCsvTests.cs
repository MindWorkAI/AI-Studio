using System.Text;

using AIStudio.Assistants.BatchProcessing;
using AIStudio.Tools;

namespace AIStudio.Tests.Assistants;

/// <summary>
/// Checks that the batch processing assistant reads its CSV files back as it wrote them.
/// </summary>
/// <remarks>
/// A continued run finds its documents by the column of the file in the log and takes the answers of the previous
/// run from the results table. Both went through the guard of CsvWriter against formulas, which the reader has to
/// take off again: otherwise, a document whose name starts with = would be processed again, and an answer would gain
/// another apostrophe with every continued run.
/// </remarks>
[TestFixture]
public sealed class BatchProcessingCsvTests
{
    private static readonly string[] TEXTS =
    [
        "=report.pdf",
        "=1+1",
        "'=1+1",
        "-5",
        "+49 30 1234567",
        "@SUM(A1:A2)",
        "=HYPERLINK(\"https://example.org\"; \"Click\")",
        "-first line;\nsecond line",
        "\tindented",
        "ä ß € é ø ş ł ж 日本 한 a" + (char)0x0308,
        "=ä ß € é ø ş ł ж 日本 한",
        "An answer, as plain as it gets."
    ];

    [TestCase(';')]
    [TestCase(',')]
    [TestCase('|')]
    [TestCase('\t')]
    public void EveryFieldComesBackAsItWasWritten(char separator)
    {
        var content = new StringBuilder();
        content.Append(CsvWriter.ToRow(separator, "File", "Result")).Append(CsvWriter.ROW_END);
        foreach (var text in TEXTS)
            content.Append(CsvWriter.ToRow(separator, text, text)).Append(CsvWriter.ROW_END);

        var rows = BatchProcessingCsv.ParseWithDetectedSeparator(content.ToString(), [2], separator);

        Assert.That(rows.Skip(1).Select(row => row.ToArray()), Is.EqualTo(TEXTS.Select(text => new[] { text, text })));
    }

    [Test]
    public void AFileWrittenBeforeTheGuardStaysReadable()
    {
        var rows = BatchProcessingCsv.ParseWithDetectedSeparator("File;Result\r\n=report.pdf;=1+1\r\n", [2], ';');

        Assert.That(rows[1], Is.EqualTo(new[] { "=report.pdf", "=1+1" }), "A run started before the guard existed must still be continuable.");
    }
}