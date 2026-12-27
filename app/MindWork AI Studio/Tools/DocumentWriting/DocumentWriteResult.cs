using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.Word;

namespace AIStudio.Tools.DocumentWriting;

/// <summary>
/// How writing a document ended, and what the reader of the document should know about it.
/// </summary>
/// <remarks>
/// The writer reports facts and says nothing to the user: an export shows a message for each of them, a batch run notes
/// them in the row of the file, and a tool tells the model. DocumentExport holds the texts for the user.
/// </remarks>
/// <param name="Outcome">How it ended.</param>
/// <param name="Preparation">What came out of working out what goes where in the template; null when nobody was asked to.</param>
/// <param name="FillResult">How filling the template by its plan ended; null without a plan.</param>
/// <param name="FormulaOutcome">How it went to turn the formulas into Word formulas. Without a template, Pandoc converts them along with the text.</param>
internal sealed record DocumentWriteResult(DocumentWriteOutcome Outcome, DocumentTemplateFillingPreparation? Preparation = null, WordFillResult? FillResult = null, WordFormulaOutcome FormulaOutcome = WordFormulaOutcome.CONVERTED)
{
    /// <summary>
    /// Whether somebody was asked to work out what goes where in the template, but the document holds the text as
    /// without a plan, see DocumentWriteTemplate.
    /// </summary>
    public bool LacksItsPlan => this.Preparation is { Filling: null } || this.FillResult is { Outcome: not WordFillOutcome.FILLED };
}