using AIStudio.Tools.FileSearch;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileSearch;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// The folders which Find Files searches in a chat, with buttons to add and remove them.
/// </summary>
/// <remarks>
/// The folders stay with the chat, see ChatThread.SearchFolders. Each of them shows whether a search
/// can reach it right now: a folder on a drive which is not connected, or which the exclusion list
/// leaves out, stays chosen and counts again once it is back.
/// </remarks>
public partial class ChatSearchFolderSelection : MSGComponentBase
{
    /// <summary>
    /// The folders the user chose for the chat, as full paths.
    /// </summary>
    [Parameter]
    public IReadOnlyList<string> Folders { get; set; } = [];

    [Parameter]
    public EventCallback<List<string>> FoldersChanged { get; set; }

    [Parameter]
    public bool Disabled { get; set; }

    [Inject]
    private ToolRegistry ToolRegistry { get; init; } = null!;

    [Inject]
    private ToolSettingsService ToolSettingsService { get; init; } = null!;

    [Inject]
    private RustService RustService { get; init; } = null!;

    private FindFilesSettings settings = FindFilesTool.ReadSettings(new Dictionary<string, string>());
    private FileSearchRootSet roots = FileSearchRootSet.EMPTY;
    private bool isDirectoryDialogOpen;

    protected override async Task OnInitializedAsync()
    {
        this.ApplyFilters([], [ Event.CONFIGURATION_CHANGED ]);
        await base.OnInitializedAsync();
        this.settings = await FindFilesTool.LoadSettingsAsync(this.ToolRegistry, this.ToolSettingsService);
    }

    protected override void OnParametersSet()
    {
        this.CheckFolders();
        base.OnParametersSet();
    }

    /// <summary>
    /// What the AI searches in this chat, in one sentence or two.
    /// </summary>
    /// <remarks>
    /// The fixed folders of the settings are named by the folders they stand for on this computer, as the settings
    /// show them, unless the home folder is the only one, as by default.
    /// </remarks>
    private string Explanation
    {
        get
        {
            if (this.settings.FixedFolders.Count == 0)
            {
                return this.Folders.Count == 0
                    ? TA("The settings of Find Files allow only the folders you choose here. Add a folder so that the AI can search for files.")
                    : T("The AI searches only the folders below.");
            }

            if (this.settings.SearchesOnlyTheHomeFolder)
            {
                return this.Folders.Count == 0
                    ? TA("The AI searches your home folder. Add a folder to search outside of it as well, such as another drive.")
                    : TA("The AI searches your home folder and the folders below.");
            }

            var fixedFolders = string.Join(", ", FolderList.Resolve(this.settings.FixedFolders, FolderList.HomeFolder).Select(folder => folder.FullPath ?? folder.Text));
            return this.Folders.Count == 0
                ? string.Format(TA("The AI searches the fixed folders from the settings of Find Files: {0}. Add a folder to search another one as well."), fixedFolders)
                : string.Format(T("The AI searches the folders below and the fixed folders from the settings of Find Files: {0}."), fixedFolders);
        }
    }

    /// <summary>
    /// Finds out which folders a search can reach right now, as the tool will when it runs.
    /// </summary>
    private void CheckFolders() => this.roots = FindFilesTool.ResolveRoots(this.settings, this.Folders, FolderList.HomeFolder);

    /// <summary>
    /// Why a search cannot reach a folder right now, or null when it can.
    /// </summary>
    /// <param name="folder">The folder, as the chat keeps it.</param>
    private string? GetIssue(string folder)
    {
        if (this.roots.MissingFolders.Contains(folder, StringComparer.Ordinal))
            return T("Not available right now");

        if (this.roots.ExcludedFolders.Contains(folder, StringComparer.Ordinal))
            return T("Excluded in the tool settings");

        return null;
    }

    private async Task AddFolderAsync()
    {
        if (this.Disabled || this.isDirectoryDialogOpen)
            return;

        this.isDirectoryDialogOpen = true;
        try
        {
            var response = await this.RustService.SelectDirectory(T("Select a folder for the AI to search"), this.Folders.Count > 0 ? this.Folders[^1] : null);
            if (response.UserCancelled)
                return;

            // The exclusion list may have changed since the selection opened:
            this.settings = await FindFilesTool.LoadSettingsAsync(this.ToolRegistry, this.ToolSettingsService);
            var additions = ChatSearchFolders.Add(this.Folders, [response.SelectedDirectory], FolderList.HomeFolder, this.settings.Exclusions);
            await ChatSearchFolderNotices.ReportAsync(this.MessageBus, additions);
            if (additions.Added.Count > 0)
                await this.FoldersChanged.InvokeAsync([..additions.Folders]);
        }
        finally
        {
            this.isDirectoryDialogOpen = false;
        }
    }

    private async Task RemoveFolderAsync(string folder) => await this.FoldersChanged.InvokeAsync([..this.Folders.Where(chosenFolder => !string.Equals(chosenFolder, folder, StringComparison.Ordinal))]);

    protected override async Task ProcessIncomingMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data) where T : default
    {
        switch (triggeredEvent)
        {
            // The search scope or the exclusion list may have changed:
            case Event.CONFIGURATION_CHANGED:
                this.settings = await FindFilesTool.LoadSettingsAsync(this.ToolRegistry, this.ToolSettingsService);
                this.CheckFolders();
                await this.InvokeAsync(this.StateHasChanged);
                break;
        }
    }
}