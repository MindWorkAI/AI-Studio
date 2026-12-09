using AIStudio.Tools.ToolCallingSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Asks the user whether a tool call may run: the tool, the arguments the model chose, and one button per decision.
/// </summary>
/// <remarks>
/// The tool calling loop waits for the answer, see ToolApprovalRequest. The component shows nothing once the
/// request is answered, so a host which still holds the request needs no check of its own.
/// </remarks>
public partial class ToolCallApproval : MSGComponentBase
{
    /// <summary>
    /// The tool call which waits for the user.
    /// </summary>
    [Parameter, EditorRequired]
    public ToolApprovalRequest Request { get; set; } = null!;

    /// <summary>
    /// The CSS classes of the request, e.g., a margin to the text above it.
    /// </summary>
    [Parameter]
    public string Class { get; set; } = string.Empty;

    /// <summary>
    /// Called once the user answered, so that the host shows what comes next, such as the status of the running tool.
    /// </summary>
    [Parameter]
    public EventCallback Answered { get; set; }

    /// <summary>
    /// Passes on what the user decided about the call.
    /// </summary>
    /// <remarks>
    /// The buttons disappear right away, before the tool calling loop takes the request away: the tool may
    /// take a while, and a second click must not look as if it did anything.
    /// </remarks>
    private async Task AnswerAsync(ToolApprovalDecision decision)
    {
        this.Request.Answer(decision);
        await this.Answered.InvokeAsync();
    }
}