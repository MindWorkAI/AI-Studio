using System.IO.Compression;

using AIStudio.Tools;
using AIStudio.Tools.Services;
using AIStudio.Tools.Word;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;

using M = DocumentFormat.OpenXml.Math;

namespace AIStudio.Tests.Tools.Word;

/// <summary>
/// Checks how the LaTeX of formulas becomes Word formulas.
/// </summary>
/// <remarks>
/// What Pandoc makes of a formula is checked with the Pandoc of this computer; without one, as on the servers of the
/// pipeline, that test is skipped. All others need no Pandoc.
/// </remarks>
[TestFixture]
public sealed class WordFormulaConverterTests
{
    private const string FRACTION = "<m:oMath><m:f><m:num><m:r><m:t>a</m:t></m:r></m:num><m:den><m:r><m:t>b</m:t></m:r></m:den></m:f></m:oMath>";

    private string folder = string.Empty;

    [SetUp]
    public void CreateFolder() => this.folder = Directory.CreateDirectory(Path.Join(TestHost.DATA_DIRECTORY, $"formulas größe 日本 {Guid.NewGuid():N}")).FullName;

    [TearDown]
    public void DeleteFolder() => Directory.Delete(this.folder, true);

    [Test]
    public async Task EachParagraphHoldsTheFormulaOfItsPlace()
    {
        WordFormula first = new(@"\frac{a}{b}", false), unknown = new(@"\unknown", false), second = new(@"\frac{a}{b}", true);
        var formulas = await this.ReadAsync($"<w:p>{FRACTION}</w:p><w:p><w:r><w:t>$\\unknown$</w:t></w:r></w:p><w:p><m:oMathPara>{FRACTION}</m:oMathPara></w:p>", first, unknown, second);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(formulas?.Contains(first), Is.True);
            Assert.That(formulas?.Contains(unknown), Is.False, "Pandoc wrote the formula as text, so it stays LaTeX.");
            Assert.That(formulas?.Contains(second), Is.True);
        }
    }

    [Test]
    public async Task WhatEarlierVersionsOfPandocWriteFitsTheSchema()
    {
        WordFormula matrix = new("matrix", true), text = new("text", false);
        var formulas = await this.ReadAsync(
            """
            <w:p><m:oMathPara><m:oMath><m:m><m:mPr><m:mcs><m:mc><m:mcPr><m:mcJc m:val="center" /><m:count m:val="1" /></m:mcPr></m:mc></m:mcs></m:mPr><m:mr><m:e><m:r><m:t>a</m:t></m:r></m:e></m:mr></m:m></m:oMath></m:oMathPara></w:p>
            <w:p><m:oMath><m:r><m:rPr><m:nor /><m:sty m:val="p" /></m:rPr><m:t> if ä ß 日本 </m:t></m:r></m:oMath></w:p>
            """, matrix, text);

        using var file = TestWordTemplate.Create();
        WordDocumentWriter.Write(file, "$$matrix$$\n\nThen $text$.", WordHeadingLevels.AS_THEY_ARE, formulas);
        using var document = WordprocessingDocument.Open(file, false);
        var plainText = document.MainDocumentPart!.Document!.Body!.Descendants<M.Text>().Last();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ValidationErrorsOf(document), Is.Empty);
            Assert.That(plainText.Text, Is.EqualTo(" if ä ß 日本 "));
            Assert.That(plainText.Space?.Value, Is.EqualTo(SpaceProcessingModeValues.Preserve));
        }
    }

    [TestCase("""<m:oMath><m:r><w:drawing /><m:t>a</m:t></m:r></m:oMath>""")]
    [TestCase("""<m:oMath><m:r><w:fldSimple w:instr=" INCLUDEPICTURE https://example.org " /></m:r></m:oMath>""")]
    [TestCase("""<m:oMath><m:r><m:t r:id="rId1">a</m:t></m:r></m:oMath>""")]
    [TestCase("""<m:oMath /><m:oMath />""")]
    public async Task AnythingButAFormulaIsNotTakenOver(string content)
    {
        WordFormula formula = new("a", false);
        var formulas = await this.ReadAsync($"<w:p>{content}</w:p>", formula);
        Assert.That(formulas?.Contains(formula), Is.False);
    }

    [Test]
    public async Task WithAnotherNumberOfParagraphsNoFormulaIsTakenOver()
    {
        Assert.That(await this.ReadAsync($"<w:p>{FRACTION}</w:p><w:p />", new WordFormula("a", false)), Is.Null, "Nothing tells which paragraph belongs to which formula.");
    }

    [TestCase("With $a$.", nameof(WordFormulaOutcome.NO_PANDOC))]
    [TestCase("Without a formula.", nameof(WordFormulaOutcome.CONVERTED), Description = "Pandoc is not needed then.")]
    public async Task WithoutPandocFormulasStayLatex(string markdown, string expected)
    {
        // A file which nobody can run stands in for a missing Pandoc, also on a computer which has one:
        Directory.CreateDirectory(Path.Join(this.folder, "pandoc"));
        await File.WriteAllTextAsync(Path.Join(this.folder, "pandoc", PandocProcessBuilder.PandocExecutableName), string.Empty);
        using var rustService = new RustService(new PandocTestRuntime(this.folder));

        var conversion = await WordFormulaConverter.ConvertAsync(rustService, WordContent.Of(markdown), null, CancellationToken.None);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(conversion.Outcome.ToString(), Is.EqualTo(expected));
            Assert.That(conversion.Formulas, Is.SameAs(WordFormulas.NONE));
        }
    }

    [Test]
    public async Task ACanceledExportStops()
    {
        using var rustService = new RustService(new PandocTestRuntime());
        await Assert.CatchAsync<OperationCanceledException>(() => WordFormulaConverter.ConvertAsync(rustService, WordContent.Of("With $a$."), null, new CancellationToken(true)));
    }

    [Test]
    public async Task PandocTurnsLatexIntoWordFormulas()
    {
        const string MARKDOWN = """
            With $E = mc^2 \tag{1}$, $\lim_{x \to 0} f$, $\ce{H2O}$, $\ket{\psi}$, and $x \text{ if } y$, but
            $\unknown{x}$, $\input{/etc/hosts}$, and $`c`$.

            $$\lim_{x \to 0} f$$

            \[
            \begin{pmatrix} a & b \\ c & d \end{pmatrix}
            + 1
            \]
            """;

        using var rustService = new RustService(new PandocTestRuntime());
        var content = WordContent.Of(MARKDOWN);
        var conversion = await WordFormulaConverter.ConvertAsync(rustService, content, null, CancellationToken.None);
        if (conversion.Outcome is WordFormulaOutcome.NO_PANDOC)
            Assert.Ignore("This computer has no Pandoc.");

        using var file = TestWordTemplate.Create();
        WordDocumentWriter.Write(file, content.Markdown, WordHeadingLevels.AS_THEY_ARE, conversion.Formulas);
        using var document = WordprocessingDocument.Open(file, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        var text = string.Concat(body.Descendants<DocumentFormat.OpenXml.Wordprocessing.Text>().Select(run => run.Text));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(conversion.Outcome, Is.EqualTo(WordFormulaOutcome.CONVERTED));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
            Assert.That(body.Descendants<M.OfficeMath>().Count(), Is.EqualTo(7));
            Assert.That(body.Descendants<M.Paragraph>().Count(), Is.EqualTo(2), "Two of them stand on lines of their own.");
            Assert.That(body.Descendants<M.OfficeMath>().First().InnerText, Does.EndWith("(1)"));
            Assert.That(body.Descendants<M.LimitLower>().Count(), Is.EqualTo(1), "Only on a line of its own, the limit stands below its sign.");
            Assert.That(text, Does.Contain(@"$\unknown{x}$").And.Contain(@"$\input{/etc/hosts}$").And.Contain("$`c`$"), "What Pandoc does not know, what reaches for a file, and what would end the notation stays as it is.");
        }
    }

    private async Task<WordFormulas?> ReadAsync(string paragraphs, params WordFormula[] formulas)
    {
        var path = Path.Join(this.folder, "formulas.docx");
        await using (var archive = await ZipFile.OpenAsync(path, ZipArchiveMode.Create))
        {
            await using var writer = new StreamWriter(await archive.CreateEntry("word/document.xml").OpenAsync());
            await writer.WriteAsync($"""<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main" xmlns:m="http://schemas.openxmlformats.org/officeDocument/2006/math" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><w:body>{paragraphs}<w:sectPr /></w:body></w:document>""");
        }

        return await WordFormulaConverter.ReadAsync(path, formulas, CancellationToken.None);
    }

    private static List<string> ValidationErrorsOf(WordprocessingDocument document) => new OpenXmlValidator(FileFormatVersions.Office2019)
        .Validate(document)
        .Select(error => $"{error.Part?.Uri} {error.Path?.XPath}: {error.Description}")
        .ToList();
}