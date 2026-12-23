using AIStudio.Tools.Word;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tests.Tools.Word;

/// <summary>
/// Checks how the formulas of an answer get into a Word template.
/// </summary>
[TestFixture]
public sealed class WordFormulaWritingTests
{
    [TestCase("$$", "$$")]
    [TestCase(@"\[", @"\]")]
    [TestCase("```latex", "```")]
    public void AFormulaOnItsOwnLinesKeepsItsLatex(string openingMarker, string closingMarker)
    {
        using var file = Write($"The sum:\n{openingMarker}\na\n+ b\n- c\n{closingMarker}\nis small.");
        using var document = WordprocessingDocument.Open(file, false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(document), Is.Empty);
            Assert.That(ParagraphsOf(document).Select(LinesOf), Is.EqualTo(new[] { "The sum:", "$$|a|+ b|- c|$$", "is small." }), "No line of it becomes an item of a list, and the backslashes of the brackets are not lost.");
        }
    }

    private static MemoryStream Write(string markdown)
    {
        var file = TestWordTemplate.Create();
        WordDocumentWriter.Write(file, markdown, WordHeadingLevels.AS_THEY_ARE);
        file.Position = 0;
        return file;
    }

    private static List<W.Paragraph> ParagraphsOf(WordprocessingDocument document) => document.MainDocumentPart!.Document!.Body!.Elements<W.Paragraph>().ToList();

    /// <summary>
    /// The text of a paragraph, with a bar for each line break.
    /// </summary>
    private static string LinesOf(W.Paragraph paragraph) => string.Concat(paragraph.Descendants().Select(element => element switch
    {
        W.Text text => text.Text,
        W.Break => "|",

        _ => string.Empty,
    }));

    private static List<string> ValidationErrorsOf(WordprocessingDocument document) => new OpenXmlValidator(FileFormatVersions.Office2019)
        .Validate(document)
        .Select(error => $"{error.Part?.Uri} {error.Path?.XPath}: {error.Description}")
        .ToList();
}