using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.DocumentWriting;
using AIStudio.Tools.Word;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Tells the model what a finished document lacks, or holds other than it asked for, cf. the notices of an export.
/// </summary>
internal static class CreatedDocumentIssues
{
    /// <summary>
    /// What became of the text without anybody who decides what goes where in the template.
    /// </summary>
    public const string TEXT_REPLACED_THE_BODY = "The text took the place of the whole body of the document template, its sample text included.";

    /// <summary>
    /// How many parts of the text, which the document lacks, the model reads about.
    /// </summary>
    private const int MAX_NAMED_PARTS = 3;

    /// <summary>
    /// How long the beginning of such a part may be.
    /// </summary>
    private const int MAX_NAMED_LENGTH = 80;

    /// <summary>
    /// Lists the issues.
    /// </summary>
    /// <param name="result">How writing the document ended.</param>
    /// <param name="content">The text which went into the template; null without a template.</param>
    public static IEnumerable<string> Of(DocumentWriteResult result, WordContent? content)
    {
        if (result.Preparation is { Filling: null } preparation)
            yield return $"{ReasonOf(preparation.Issue)} {TEXT_REPLACED_THE_BODY}";

        if (result.FillResult is { Outcome: not WordFillOutcome.FILLED })
            yield return $"AI Studio could not write the text where the AI model placed it in the document template. {TEXT_REPLACED_THE_BODY}";

        // The model wrote these words itself, so they need no filter:
        if (content is not null && result.FillResult is { OmittedBlocks: { Count: > 0 } omitted })
        {
            var named = string.Join(", ", omitted.Take(MAX_NAMED_PARTS).Select(index => $"'{content.BeginningOf(index, MAX_NAMED_LENGTH)}'"));
            yield return $"The AI model which filled the document template left parts of the text out ({omitted.Count}). They begin with: {named}{(omitted.Count > MAX_NAMED_PARTS ? ", …" : ".")}";
        }

        // Only how many, since the places may go by a text of the template, see WordFillResult.UnwrittenPlaces:
        if (result.FillResult is { UnwrittenPlaces.Count: > 0 and var count })
            yield return $"The document lacks some of the values ({count}), since the template marks their places in a way AI Studio cannot write into.";

        if (result.FormulaOutcome is WordFormulaOutcome.NO_PANDOC)
            yield return "The formulas of the document are still LaTeX, since only an up-to-date version of Pandoc turns them into formulas of Word, and this computer has none.";

        if (result.FormulaOutcome is WordFormulaOutcome.FAILED)
            yield return "The formulas of the document are still LaTeX, since they could not be turned into formulas of Word.";
    }

    private static string ReasonOf(DocumentTemplateFillingIssue issue) => issue switch
    {
        DocumentTemplateFillingIssue.TEMPLATE_UNREADABLE => "AI Studio could not read the places of the document template.",
        DocumentTemplateFillingIssue.TEMPLATE_TOO_LONG => "The document template is too long for an AI model to analyze it.",
        DocumentTemplateFillingIssue.NO_PROVIDER_FOR_ANALYSIS => "The settings of the user allow no AI model to analyze the document template.",
        DocumentTemplateFillingIssue.NO_PROVIDER => "The settings of the user allow no AI model to see this text and fill the document template.",
        DocumentTemplateFillingIssue.NO_USABLE_ANALYSIS => "The AI model gave no usable analysis of the document template.",

        _ => "The AI model gave no usable answer about what goes where in the document template.",
    };
}