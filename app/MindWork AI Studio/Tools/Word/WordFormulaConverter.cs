using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

using AIStudio.Tools.Services;

using M = DocumentFormat.OpenXml.Math;

namespace AIStudio.Tools.Word;

/// <summary>
/// Turns the LaTeX of formulas into Word formulas.
/// </summary>
/// <remarks>
/// Word knows no LaTeX in a file, so Pandoc converts the formulas, all of one export in a single call. It gets nothing
/// but the formulas, never the text, the links, or the pictures of the export, and reads them through the same filter as
/// any export, see PandocExportFilter. Of the document which Pandoc writes, only the formulas are taken over, and only
/// those which hold nothing but the elements of a formula, so that nothing which loads or links to something gets into
/// the document of the user this way.
///
/// A formula which cannot be converted stays LaTeX. No failure here keeps the user from getting the document.
/// </remarks>
internal static class WordFormulaConverter
{
    /// <summary>
    /// The part of a Word document which holds its text.
    /// </summary>
    private const string TEXT_PART = "word/document.xml";

    /// <summary>
    /// How long Pandoc may take. Hundreds of formulas take less than a second, so whatever takes longer hangs.
    /// </summary>
    private static readonly TimeSpan TIME_LIMIT = TimeSpan.FromSeconds(30);

    private static readonly XNamespace MATH = "http://schemas.openxmlformats.org/officeDocument/2006/math";
    private static readonly XNamespace WORD = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XName SPACE = XNamespace.Xml + "space";

    private static readonly ILogger LOGGER = Program.LOGGER_FACTORY.CreateLogger(nameof(WordFormulaConverter));

    /// <summary>
    /// Converts the formulas of an export.
    /// </summary>
    /// <param name="rustService">The Rust service, used to build the Pandoc call.</param>
    /// <param name="content">The content of the export.</param>
    /// <param name="plan">What goes where in the template, with what the AI task wrote; null without a plan.</param>
    /// <param name="token">Tells that the user canceled the export.</param>
    /// <returns>The Word formulas, and why there are none when it did not work.</returns>
    /// <exception cref="OperationCanceledException">The user canceled the export.</exception>
    public static async Task<WordFormulaConversion> ConvertAsync(RustService rustService, WordContent content, WordFillPlan? plan, CancellationToken token)
    {
        try
        {
            var formulas = content.FormulasOf(plan).Where(formula => MarkdownOf(formula) is not null).ToList();
            if (formulas.Count is 0)
                return new(WordFormulaOutcome.CONVERTED, WordFormulas.NONE);

            var pandoc = await Pandoc.CheckAvailabilityAsync(rustService, showMessages: false);
            token.ThrowIfCancellationRequested();
            if (!pandoc.IsAvailable)
            {
                LOGGER.LogInformation("The {Count} formulas of the export stay LaTeX in the Word template, because Pandoc is not available.", formulas.Count);
                return new(WordFormulaOutcome.NO_PANDOC, WordFormulas.NONE);
            }

            if (await ConvertAsync(rustService, formulas, token) is { } wordFormulas)
                return new(WordFormulaOutcome.CONVERTED, wordFormulas);

            LOGGER.LogWarning("The {Count} formulas of the export stay LaTeX in the Word template, because Pandoc could not convert them.", formulas.Count);
        }
        catch (Exception e) when (!token.IsCancellationRequested)
        {
            LOGGER.LogWarning(e, "The formulas of the export stay LaTeX in the Word template.");
        }

        // PandocExport does not throw when it is canceled:
        token.ThrowIfCancellationRequested();
        return new(WordFormulaOutcome.FAILED, WordFormulas.NONE);
    }

    /// <summary>
    /// Has Pandoc convert the formulas, each into a paragraph of a Word document, and reads them from there.
    /// </summary>
    /// <returns>The Word formulas; null when Pandoc failed or took too long.</returns>
    private static async Task<WordFormulas?> ConvertAsync(RustService rustService, List<WordFormula> formulas, CancellationToken token)
    {
        using var timeLimit = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeLimit.CancelAfter(TIME_LIMIT);
        var documentPath = TemporaryFiles.GetFilePath(".docx");
        try
        {
            var markdown = string.Join("\n\n", formulas.Select(MarkdownOf));
            return await PandocExport.ConvertAsync(rustService, markdown, documentPath, FileExportFormat.MICROSOFT_WORD, timeLimit.Token) ? await ReadAsync(documentPath, formulas, timeLimit.Token) : null;
        }
        finally
        {
            File.Delete(documentPath);
        }
    }

    /// <summary>
    /// Reads the Word formulas from the document which Pandoc wrote.
    /// </summary>
    /// <remarks>
    /// The document is read as an archive, since the Open XML SDK would copy it into the temporary folder of the system.
    /// </remarks>
    /// <param name="documentPath">The path of the document.</param>
    /// <param name="formulas">The formulas, in the order in which Pandoc got them.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The Word formulas; null when the document does not hold a paragraph for each formula, so that nothing
    /// tells which one belongs to which.</returns>
    internal static async Task<WordFormulas?> ReadAsync(string documentPath, IReadOnlyList<WordFormula> formulas, CancellationToken token)
    {
        await using var archive = await ZipFile.OpenReadAsync(documentPath, token);
        var part = archive.GetEntry(TEXT_PART) ?? throw new InvalidDataException("The document which Pandoc wrote has no text.");
        await using var content = await part.OpenAsync(token);
        using var reader = XmlReader.Create(content, new XmlReaderSettings { Async = true, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var document = await XDocument.LoadAsync(reader, LoadOptions.PreserveWhitespace, token);

        var paragraphs = document.Descendants(WORD + "body").Elements(WORD + "p").ToList();
        if (paragraphs.Count != formulas.Count)
        {
            LOGGER.LogWarning("Pandoc wrote {ParagraphCount} paragraphs for {FormulaCount} formulas.", paragraphs.Count, formulas.Count);
            return null;
        }

        var converted = new Dictionary<WordFormula, M.OfficeMath>();
        for (var index = 0; index < formulas.Count; index++)
            if (paragraphs[index].Descendants(MATH + "oMath").ToList() is [var math] && HoldsNothingButMath(math))
            {
                Correct(math);
                converted[formulas[index]] = new M.OfficeMath(math.ToString(SaveOptions.DisableFormatting));
            }

        return new WordFormulas(converted);
    }

    /// <summary>
    /// Writes a formula as Pandoc reads it. The kind matters, since Pandoc places, e.g., the limits of a sum by it.
    /// </summary>
    /// <returns>The Markdown, which becomes one paragraph; null for a formula which this notation cannot hold.</returns>
    private static string? MarkdownOf(WordFormula formula)
    {
        if (formula.IsOnItsOwnLine)
        {
            var fence = MarkdownFence.Around([formula.Latex]);
            return $"{fence}math\n{formula.Latex}\n{fence}";
        }

        // A backtick would end the notation. A formula within a line never spans several lines, as Markdig reads it:
        return formula.Latex.Contains('`') ? null : $"$`{formula.Latex}`$";
    }

    private static bool HoldsNothingButMath(XElement math) => math.DescendantsAndSelf().All(element => element.Name.Namespace == MATH
        && element.Attributes().All(attribute => attribute.IsNamespaceDeclaration || attribute.Name.Namespace == MATH || attribute.Name == SPACE));

    /// <summary>
    /// Corrects what versions of Pandoc before 3.12.1 write against the schema of Word: the columns of a matrix state
    /// their alignment before their number, and plain text states a style of letters. Besides, plain text needs to say
    /// that the spaces at its ends count, which no version of Pandoc does.
    /// </summary>
    private static void Correct(XElement math)
    {
        foreach (var count in math.Descendants(MATH + "mcPr").Elements(MATH + "count").ToList())
        {
            var column = count.Parent!;
            count.Remove();
            column.AddFirst(count);
        }

        foreach (var properties in math.Descendants(MATH + "rPr").Where(properties => properties.Element(MATH + "nor") is not null).ToList())
            properties.Elements().Where(property => property.Name == MATH + "sty" || property.Name == MATH + "scr").Remove();

        foreach (var text in math.Descendants(MATH + "t").Where(text => text.Value != text.Value.Trim()))
            text.SetAttributeValue(SPACE, "preserve");
    }
}