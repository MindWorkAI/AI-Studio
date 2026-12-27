using AIStudio.Tools.Word;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;

using W = DocumentFormat.OpenXml.Wordprocessing;

using static AIStudio.Tests.Tools.Word.TestWordFormulas;

namespace AIStudio.Tests.Tools.Word;

/// <summary>
/// Checks how the formulas of an answer get into a Word template.
/// </summary>
/// <remarks>
/// Only the formulas a, b, and c become Word formulas here; any other stays LaTeX, as all of them do without Pandoc.
/// </remarks>
[TestFixture]
public sealed class WordFormulaWritingTests
{
    private static readonly WordFormulas FORMULAS = Of("a", "b", "c");

    [TestCase("$$", "$$")]
    [TestCase(@"\[", @"\]")]
    [TestCase("```latex", "```")]
    public void AFormulaOnItsOwnLinesKeepsItsLatex(string openingMarker, string closingMarker)
    {
        using var file = Write($"The sum:\n{openingMarker}\nx\n+ y\n- z\n{closingMarker}\nis small.");
        using var document = WordprocessingDocument.Open(file, false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(document), Is.Empty);
            Assert.That(ShownParagraphsOf(document), Is.EqualTo(new[] { "The sum:", "$$|x|+ y|- z|$$", "is small." }), "No line of it becomes an item of a list, and the backslashes of the brackets are not lost.");
        }
    }

    [TestCase("With $a$ and **$b$**, not `$c$`.", "With [a] and [b], not $c$.")]
    [TestCase("See [the sum $a$](https://example.org/).", "See the sum [a].")]
    [TestCase("With $a$ and $x$.", "With [a] and $x$.", Description = "A formula without a Word formula stays LaTeX.")]
    [TestCase("The sum $$a$$ is small.", "The sum [a] is small.", Description = "Something else stands on the line.")]
    [TestCase("$$a$$", "[[a]]")]
    [TestCase("The sum:\n$$a$$\nis small.", "The sum:|[[a]]|is small.")]
    [TestCase("$$a$$\n$$b$$", "[[a]]|[[b]]")]
    [TestCase("The sum:\n$$x$$\nis small.", "The sum: $$x$$ is small.")]
    [TestCase("# The sum $a$", "The sum [a]")]
    [TestCase("$a$", "[a]·", Description = "Word would center it otherwise.")]
    [TestCase("# $$a$$", "[a]·", Description = "A heading is a line already.")]
    public void AFormulaWithinAParagraphBecomesAWordFormula(string markdown, string expected)
    {
        using var file = Write(markdown);
        using var document = WordprocessingDocument.Open(file, false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(document), Is.Empty);
            Assert.That(ShownParagraphsOf(document), Is.EqualTo(new[] { expected }));
        }
    }

    [TestCase("$$\na\n$$")]
    [TestCase("\\[\na\n\\]")]
    [TestCase("```math\na\n```")]
    public void AFormulaOnItsOwnLinesBecomesAWordFormula(string formula)
    {
        using var file = Write($"The sum:\n{formula}\nis small.");
        using var document = WordprocessingDocument.Open(file, false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(document), Is.Empty);
            Assert.That(ShownParagraphsOf(document), Is.EqualTo(new[] { "The sum:", "[[a]]", "is small." }));
        }
    }

    [TestCase("a", "b", "[a]·", "[[b]]")]
    [TestCase("x", "y", "$$|x|$$", "$$|y|$$", Description = "The same holds for formulas which stay LaTeX.")]
    public void AFormulaStaysInItsListItem(string first, string second, string shownFirst, string shownSecond)
    {
        using var file = Write($"1. $$\n   {first}\n   $$\n2. The sum:\n   $$\n   {second}\n   $$\n   is small.\n3. The end.");
        using var document = WordprocessingDocument.Open(file, false);

        var properties = document.MainDocumentPart!.Document!.Body!.Elements<W.Paragraph>().Select(paragraph => paragraph.ParagraphProperties).ToList();
        var instances = properties.Select(ofParagraph => ofParagraph?.NumberingProperties?.NumberingId?.Val?.Value).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(document), Is.Empty);
            Assert.That(ShownParagraphsOf(document), Is.EqualTo(new[] { shownFirst, "The sum:", shownSecond, "is small.", "The end." }), "The formula at the start follows the number of its item.");
            Assert.That(new[] { instances[0], instances[1], instances[4] }, Is.All.EqualTo(instances[0]).And.All.GreaterThan(0), "The item which starts with a formula keeps its number.");
            Assert.That(new[] { instances[2], instances[3] }, Is.All.Zero);
            Assert.That(properties[2]?.Indentation?.Left?.Value, Is.Not.Null.And.EqualTo(properties[3]?.Indentation?.Left?.Value), "The formula stands where the text of its item does.");
        }
    }

    [Test]
    public void AFormulaInACellFollowsItsColumn()
    {
        using var file = Write("| Name | Value |\n|---|---:|\n| Sum $a$ | $$b$$ |");
        using var document = WordprocessingDocument.Open(file, false);

        var cells = document.MainDocumentPart!.Document!.Body!.Descendants<W.TableCell>().TakeLast(2).Select(cell => cell.Elements<W.Paragraph>().Single()).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(document), Is.Empty);
            Assert.That(cells.Select(ShownIn), Is.EqualTo(new[] { "Sum [a]", "[b]·" }), "Word would center a formula which is alone in its paragraph.");
            Assert.That(cells[1].ParagraphProperties?.Justification?.Val?.Value, Is.EqualTo(W.JustificationValues.Right));
        }
    }

    [Test]
    public void AFormulaInAFootnoteFollowsItsNumber()
    {
        using var file = Write("Mars[^1] is red.\n\n[^1]: $$a$$");
        using var document = WordprocessingDocument.Open(file, false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(document), Is.Empty);
            Assert.That(ShownParagraphsOf(document), Is.EqualTo(new[] { "Mars1 is red.", string.Empty, "1 [a]·" }));
        }
    }

    [Test]
    public void TheTitleBoxShowsTheLatexOfAFormula()
    {
        using var file = Write("# The sum $a$\n\nThe text.", new TestWordTemplateOptions(TitleBox: true));
        using var document = WordprocessingDocument.Open(file, false);

        var box = document.MainDocumentPart!.Document!.Body!.Descendants<W.TextBoxContent>().Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(document), Is.Empty);
            Assert.That(box.Elements<W.Paragraph>().First().InnerText, Is.EqualTo("The sum $a$"), "The box takes the title as text.");
        }
    }

    private static MemoryStream Write(string markdown, TestWordTemplateOptions? options = null)
    {
        var file = TestWordTemplate.Create(options);
        WordDocumentWriter.Write(file, markdown, WordHeadingLevels.AS_THEY_ARE, FORMULAS);
        file.Position = 0;
        return file;
    }

    private static List<string> ValidationErrorsOf(WordprocessingDocument document) => new OpenXmlValidator(FileFormatVersions.Office2019)
        .Validate(document)
        .Select(error => $"{error.Part?.Uri} {error.Path?.XPath}: {error.Description}")
        .ToList();
}