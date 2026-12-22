using AIStudio.Components;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Dialogs;

/// <summary>
/// A confirmation dialog that can be used to ask the user for confirmation.
/// </summary>
public partial class ConfirmDialog : MSGComponentBase
{
    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = null!;

    [Parameter]
    public string Message { get; set; } = string.Empty;

    /// <summary>
    /// Optional Markdown content rendered instead of using the message property.
    /// </summary>
    [Parameter]
    public string MarkdownBody { get; set; } = string.Empty;

    /// <summary>
    /// Whether Yes deletes, replaces, or loses something, or weakens a protection, which its red says.
    /// </summary>
    /// <remarks>
    /// Most questions of the app ask before such a step, which is why this is the default. A question
    /// which only asks before going ahead, such as before a transcription, sets it to false: its Yes then
    /// takes the primary color, since red would warn of a loss which does not come.
    /// </remarks>
    [Parameter]
    public bool IsDestructive { get; set; } = true;

    private void Cancel() => this.MudDialog.Cancel();
    
    private void Confirm() => this.MudDialog.Close(DialogResult.Ok(true));
}