using AIStudio.Tools.Services;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Edits a list of folders as settings keep it, see FolderList: one row per folder, the folder dialog of the
/// system or a drop onto the editor to add folders, and a way back to the default.
/// </summary>
/// <remarks>
/// Most users know neither ~ nor %USERPROFILE%, so ~ alone reads as the home folder of the user, and every entry
/// with a placeholder shows the folder it stands for on this computer. An entry which names no folder here says
/// why, e.g., a path of Windows on a Mac, since an organization may write one list for all of its computers.
/// </remarks>
public partial class FolderListEditor : MSGComponentBase
{
    [Inject]
    private RustService RustService { get; init; } = null!;

    [Parameter]
    public string? Text { get; set; } = string.Empty;

    [Parameter]
    public EventCallback<string> TextChanged { get; set; }

    [Parameter]
    public string Label { get; set; } = string.Empty;

    [Parameter]
    public bool Disabled { get; set; }

    [Parameter]
    public bool ShowReset { get; set; } = true;

    [Parameter]
    public string ResetValue { get; set; } = string.Empty;

    private IReadOnlyList<FolderListEntry> entries = [];
    private HashSet<string> missingFolders = new(StringComparer.Ordinal);
    private string? resolvedText;
    private string notice = string.Empty;
    private bool isDirectoryDialogOpen;

    private string EditorLabel => string.IsNullOrWhiteSpace(this.Label) ? T("Folders") : this.Label;

    protected override void OnParametersSet()
    {
        //
        // Only when the list changed: a folder on a network drive may take long to answer whether it exists,
        // and the dialog renders again with every change of another field:
        //
        var text = this.Text ?? string.Empty;
        if (!string.Equals(text, this.resolvedText, StringComparison.Ordinal))
        {
            this.resolvedText = text;
            this.entries = FolderList.Resolve(FolderList.Parse(text), FolderList.HomeFolder);
            this.missingFolders = this.entries
                .Where(entry => entry.FullPath is not null && !Directory.Exists(entry.FullPath))
                .Select(entry => entry.Text)
                .ToHashSet(StringComparer.Ordinal);
        }

        base.OnParametersSet();
    }

    private string GetName(FolderListEntry entry) => string.Equals(entry.Text, FolderList.HOME_FOLDER, StringComparison.Ordinal) ? TA("Your home folder") : entry.Text;

    private string? GetIssue(FolderListEntry entry) => FolderList.DescribeIssue(entry, !this.missingFolders.Contains(entry.Text));

    private async Task AddFolderAsync()
    {
        if (this.Disabled || this.isDirectoryDialogOpen)
            return;

        this.isDirectoryDialogOpen = true;
        try
        {
            var lastFolder = this.entries.LastOrDefault(entry => entry.FullPath is not null)?.FullPath;
            var response = await this.RustService.SelectDirectory(T("Select a folder"), lastFolder);
            if (response.UserCancelled)
                return;

            var result = FolderList.TryAdd(this.Text, response.SelectedDirectory, FolderList.HomeFolder, out var newText);
            this.notice = this.DescribeAddResult(result, response.SelectedDirectory);
            if (result is FolderListAddResult.ADDED)
                await this.TextChanged.InvokeAsync(newText);
        }
        finally
        {
            this.isDirectoryDialogOpen = false;
        }
    }

    /// <summary>
    /// Adds the folders dropped onto the editor, in the order the runtime delivered them.
    /// </summary>
    /// <remarks>
    /// A list holds several folders, so every dropped folder joins it, unlike a picker for exactly one folder. A
    /// dropped file is left out rather than taken as its parent folder, see DroppedFolder: the search would cover
    /// far more than the user meant.
    /// </remarks>
    /// <param name="paths">The dropped paths.</param>
    private async Task PathsDroppedAsync(List<string> paths)
    {
        if (this.Disabled)
            return;

        var originalText = this.Text ?? string.Empty;
        var text = originalText;
        var notices = new List<string>();
        foreach (var folder in paths.Where(Directory.Exists))
        {
            var result = FolderList.TryAdd(text, folder, FolderList.HomeFolder, out var newText);
            if (result is FolderListAddResult.ADDED)
                text = newText;
            else
                notices.Add(this.DescribeAddResult(result, folder));
        }

        if (!paths.All(Directory.Exists))
            notices.Add(DroppedFolder.WarningFor(paths));

        this.notice = string.Join(' ', notices);
        if (!string.Equals(text, originalText, StringComparison.Ordinal))
            await this.TextChanged.InvokeAsync(text);
    }

    private string DescribeAddResult(FolderListAddResult result, string folderPath) => result switch
    {
        FolderListAddResult.ALREADY_LISTED => string.Format(T("The folder '{0}' is in the list already."), folderPath),
        FolderListAddResult.SEPARATOR_IN_PATH => string.Format(T("AI Studio cannot add the folder '{0}', because its path contains a semicolon or a line break, which separate the folders of this list."), folderPath),
        _ => string.Empty,
    };

    private async Task RemoveAsync(string entryText)
    {
        if (this.Disabled)
            return;

        this.notice = string.Empty;
        await this.TextChanged.InvokeAsync(FolderList.Join(FolderList.Parse(this.Text).Where(entry => !string.Equals(entry, entryText, StringComparison.Ordinal))));
    }

    private async Task RestoreDefaultAsync()
    {
        if (this.Disabled || !this.ShowReset)
            return;

        this.notice = string.Empty;
        await this.TextChanged.InvokeAsync(FolderList.Join(FolderList.Parse(this.ResetValue)));
    }
}