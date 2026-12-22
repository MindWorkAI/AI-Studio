using Microsoft.AspNetCore.Components;

namespace AIStudio.Chat;

/// <summary>
/// One line about how an answer comes about, among the parts of the answer: the model thinks or thought,
/// a tool runs, the model writes, or the answer stopped early.
/// </summary>
/// <remarks>
/// Every such line has the same icon, gap, and text size, so that their icons stand in one column. Only
/// the color tells a warning or an error apart. The row itself is the one of the tool calls, see
/// .answer-step in ContentBlockComponent.razor.css, so that a tool call, which opens its details below
/// its row, lines up with them as well. The text of the answer keeps its own place. Not to be confused
/// with AnswerStep, one part of the answer in the order it happened.
/// </remarks>
public partial class AnswerStepRow
{
    /// <summary>
    /// The icon in front of the line.
    /// </summary>
    [Parameter]
    public string Icon { get; init; } = string.Empty;

    /// <summary>
    /// What the line says.
    /// </summary>
    [Parameter]
    public RenderFragment? ChildContent { get; init; }

    /// <summary>
    /// Whether the step goes on right now: its text pulses gently then, in place of a progress bar, and in
    /// step with every other pulse of the app, such as the icon of its chat in the list (status-pulse in app.css).
    /// </summary>
    [Parameter]
    public bool IsRunning { get; init; }

    /// <summary>
    /// The color of the whole line: Default in the quiet color of the steps, Warning or Error for an answer
    /// which did not come about as it should. Any other color counts as Default.
    /// </summary>
    [Parameter]
    public Color Color { get; init; } = Color.Default;

    private string Classes => this.Color switch
    {
        Color.Warning => "answer-step is-colored mud-warning-text",
        Color.Error => "answer-step is-colored mud-error-text",
        _ => "answer-step",
    };
}