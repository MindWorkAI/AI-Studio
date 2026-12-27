using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Asks the user whether a tool call may run: the tool, the arguments the model chose, and one button per decision.
/// </summary>
/// <remarks>
/// The tool calling loop waits for the answer, see ToolApprovalRequest. The component shows nothing once the
/// request is answered, so a host which still holds the request needs no check of its own. Where the tool allows
/// it, the user may change the call first, such as the folder a file search looks in, see ToolCallAdjustment.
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

    [Inject]
    private RustService RustService { get; init; } = null!;

    [Inject]
    private ILogger<ToolCallApproval> Logger { get; init; } = null!;

    /// <summary>
    /// Whether the user is changing the call right now: the folder selection is open, or the tool is checking the choice.
    /// </summary>
    /// <remarks>
    /// The buttons wait meanwhile, so an answer always counts for the call the user sees.
    /// </remarks>
    private bool isAdjusting;

    /// <summary>
    /// Passes on what the user decided about the call.
    /// </summary>
    /// <remarks>
    /// The buttons disappear right away, before the tool calling loop takes the request away: the tool may
    /// take a while, and a second click must not look as if it did anything.
    /// </remarks>
    private async Task AnswerAsync(ToolApprovalDecision decision)
    {
        if (this.isAdjusting)
            return;

        this.Request.Answer(decision);
        await this.Answered.InvokeAsync();
    }

    /// <summary>
    /// Lets the user choose another folder for the call, starting in the folder it works in now.
    /// </summary>
    private async Task ChangeFolderAsync()
    {
        if (this.isAdjusting || this.Request.Call.Adjustment is not { Kind: ToolCallAdjustmentKind.FOLDER } adjustment)
            return;

        this.isAdjusting = true;
        try
        {
            var selection = await this.RustService.SelectDirectory(T("Select the folder for this tool call"), adjustment.Folders.Count > 0 ? adjustment.Folders[0] : null);
            if (selection.UserCancelled)
                return;

            if (await this.Request.AdjustAsync(selection.SelectedDirectory) is { } refusalMessage)
                await this.MessageBus.SendWarning(new(AppIcons.WARNING, refusalMessage));
        }
        catch (OperationCanceledException)
        {
            // The request was stopped meanwhile, and its confirmation disappears with it.
        }
        catch (Exception exception)
        {
            // An exception here would end the connection of the window; the call stays as it was instead:
            this.Logger.LogError(exception, "Could not change the folder of a tool call. ToolName={ToolName}", this.Request.ToolName);
            await this.MessageBus.SendError(new(AppIcons.ERROR, T("The folder of this tool call could not be changed.")));
        }
        finally
        {
            this.isAdjusting = false;
        }
    }
}