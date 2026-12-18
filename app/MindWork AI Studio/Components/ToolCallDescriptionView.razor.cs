using AIStudio.Tools.ToolCallingSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Says what a tool call is about to do and asks whether the user allows it, see ToolCallDescription.
/// </summary>
/// <remarks>
/// The values stand in bold, apart from the words of the app, so that a query with quotation marks and a sentence
/// of its own inside cannot pass itself off as part of the description. They are never hyphenated: a hyphen which
/// the justified text puts into a web address would change the address the user reads.
/// </remarks>
public partial class ToolCallDescriptionView : MSGComponentBase
{
    /// <summary>
    /// How a value stands in the text: never hyphenated, and broken anywhere when it is longer than the line.
    /// </summary>
    private const string VALUE_STYLE = "hyphens: none; overflow-wrap: anywhere;";

    /// <summary>
    /// What the call is about to do.
    /// </summary>
    [Parameter, EditorRequired]
    public ToolCallDescription Description { get; set; } = null!;

    /// <summary>
    /// The CSS classes of the description, e.g., a margin to the buttons below it.
    /// </summary>
    [Parameter]
    public string Class { get; set; } = string.Empty;

    private string Question => TA("Do you want to allow this request?");

    /// <summary>
    /// The pieces of the sentences, followed by the question, unless the arguments are listed between them.
    /// </summary>
    private IReadOnlyList<ToolCallTextPart> Parts => this.Description.Details.Count > 0
        ? ToolCallSentenceTemplate.Render(this.Description.Sentences)
        : ToolCallSentenceTemplate.Render([..this.Description.Sentences, new ToolCallSentence(this.Question)]);
}