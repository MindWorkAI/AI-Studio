using Microsoft.AspNetCore.Components;

namespace AIStudio.Chat;

/// <summary>
/// A formula within the text of a chat, which MathJax typesets, see InlineFormula.
/// </summary>
/// <remarks>
/// MathJax replaces the content of the element, see chat-math.js. The element is keyed by its formula, so another formula
/// gets a new element: Blazor would otherwise write it into a text which is no longer on the page.
/// </remarks>
public partial class MathJaxInline
{
    /// <summary>
    /// The formula, without the markers around it.
    /// </summary>
    [Parameter]
    public string Formula { get; init; } = string.Empty;

    /// <summary>
    /// Whether the formula gets a line of its own.
    /// </summary>
    [Parameter]
    public bool IsDisplayed { get; init; }

    private string MathText => this.IsDisplayed ? $@"\[{this.Formula}\]" : $@"\({this.Formula}\)";
}