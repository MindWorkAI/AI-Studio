using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// The content of the notification that a file is being exported, see DataFileExportRunningMessage.
/// </summary>
/// <remarks>
/// An export which reports its progress shows its current step below the name of the file, and a button which
/// cancels it, as long as that is still possible.
/// </remarks>
public partial class FileExportRunningMessage : MSGComponentBase
{
    /// <summary>
    /// The name of the file which is being written.
    /// </summary>
    [Parameter]
    public string FileName { get; set; } = string.Empty;

    /// <summary>
    /// What the export does right now, and how to cancel it; null for an export which reports neither.
    /// </summary>
    [Parameter]
    public FileExportProgress? Progress { get; set; }

    #region Overrides of ComponentBase

    protected override void OnInitialized()
    {
        if (this.Progress is { } progress)
            progress.Changed += this.OnProgressChanged;

        base.OnInitialized();
    }

    #endregion

    #region Overrides of MSGComponentBase

    protected override void DisposeResources()
    {
        if (this.Progress is { } progress)
            progress.Changed -= this.OnProgressChanged;

        base.DisposeResources();
    }

    #endregion

    private void OnProgressChanged() => this.InvokeAsync(this.StateHasChanged).Observe($"{nameof(FileExportRunningMessage)}: following the progress of an export");

    private void Cancel() => this.Progress?.Cancel();
}