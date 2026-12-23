using Markdig.Syntax.Inlines;

namespace AIStudio.Chat;

/// <summary>
/// A formula within the text of a chat which MathJax typesets instead of MudMarkdown, see InlineFormula.
/// </summary>
/// <param name="formula">The formula, without the markers around it.</param>
/// <param name="isDisplayed">True for a formula between $$, which gets a line of its own.</param>
internal sealed class MathJaxFormulaInline(string formula, bool isDisplayed) : LeafInline
{
    /// <summary>
    /// The formula, without the markers around it.
    /// </summary>
    public string Formula { get; } = formula;

    /// <summary>
    /// Whether the formula gets a line of its own.
    /// </summary>
    public bool IsDisplayed { get; } = isDisplayed;
}