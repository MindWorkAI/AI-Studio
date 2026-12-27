using AIStudio.Tools.Services;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Edits a setting which holds exactly one folder, see FolderList: the folder dialog of the system or a drop onto the
/// editor to choose it, and a way back to the default.
/// </summary>
/// <remarks>
/// The counterpart of FolderListEditor for a single folder. While the setting is empty, the editor shows the default,
/// but leaves the setting empty, so that the default still follows the computer. Whether the folder exists is for the
/// owner of the setting to judge: the write folder of the AI, e.g., comes about with the first file.
/// </remarks>
public partial class FolderEditor : MSGComponentBase
{
    /// <summary>
    /// The folder as the setting holds it, with its placeholders; empty while the default counts.
    /// </summary>
    [Parameter]
    public string? Text { get; set; } = string.Empty;

    [Parameter]
    public EventCallback<string> TextChanged { get; set; }

    [Parameter]
    public string Label { get; set; } = string.Empty;

    [Parameter]
    public bool Disabled { get; set; }

    /// <summary>
    /// The folder which counts while the setting is empty; empty when there is none.
    /// </summary>
    [Parameter]
    public string DefaultFolder { get; set; } = string.Empty;

    [Inject]
    private RustService RustService { get; init; } = null!;

    private FolderListEntry? entry;
    private string notice = string.Empty;
    private bool isDirectoryDialogOpen;

    private string EditorLabel => string.IsNullOrWhiteSpace(this.Label) ? T("Folder") : this.Label;

    private bool IsDefault => string.IsNullOrWhiteSpace(this.Text);

    private string? Issue => this.entry is null ? null : FolderList.DescribeIssue(this.entry, folderExists: true);

    protected override void OnParametersSet()
    {
        var text = this.IsDefault ? this.DefaultFolder : FolderList.Parse(this.Text).FirstOrDefault();
        this.entry = string.IsNullOrWhiteSpace(text) ? null : FolderList.Resolve(text, FolderList.HomeFolder);
        base.OnParametersSet();
    }

    private async Task ChooseFolderAsync()
    {
        if (this.Disabled || this.isDirectoryDialogOpen)
            return;

        this.isDirectoryDialogOpen = true;
        try
        {
            var response = await this.RustService.SelectDirectory(T("Select a folder"), this.entry?.FullPath);
            if (!response.UserCancelled)
                await this.TakeAsync(response.SelectedDirectory);
        }
        finally
        {
            this.isDirectoryDialogOpen = false;
        }
    }

    /// <summary>
    /// Takes the first folder dropped onto the editor, see DroppedFolder.
    /// </summary>
    /// <param name="paths">The dropped paths, in the order the runtime delivered them.</param>
    private async Task PathsDroppedAsync(List<string> paths)
    {
        if (this.Disabled)
            return;

        if (DroppedFolder.FirstUsable(paths) is { } folder)
            await this.TakeAsync(folder);
        else
            this.notice = DroppedFolder.WarningFor(paths);
    }

    private async Task TakeAsync(string folder)
    {
        // Added to an empty list, so that the folder is written as an entry of a list is:
        var result = FolderList.TryAdd(string.Empty, folder, FolderList.HomeFolder, out var text);
        this.notice = result is FolderListAddResult.SEPARATOR_IN_PATH
            ? string.Format(T("AI Studio cannot use the folder '{0}', because its path contains a semicolon or a line break."), folder)
            : string.Empty;

        if (result is FolderListAddResult.ADDED)
            await this.TextChanged.InvokeAsync(text);
    }

    private async Task ClearAsync()
    {
        if (this.Disabled)
            return;

        this.notice = string.Empty;
        await this.TextChanged.InvokeAsync(string.Empty);
    }
}