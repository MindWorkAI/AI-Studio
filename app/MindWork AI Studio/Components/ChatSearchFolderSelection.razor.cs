using AIStudio.Tools.FileSearch;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// The folders in which the AI reads and writes files in a chat, with buttons to add and remove them.
/// </summary>
/// <remarks>
/// The folders stay with the chat, see ChatThread.SearchFolders, and count for the tools which read files as well as for
/// those which write them, so one list serves both. Each folder shows whether the tools can reach it right now: a folder on a drive which is not connected, or which the exclusion list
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

    /// <summary>
    /// Whether the AI finds and reads files in the chat.
    /// </summary>
    [Parameter]
    public bool ReadsFiles { get; set; }

    /// <summary>
    /// Whether the AI writes files in the chat.
    /// </summary>
    [Parameter]
    public bool WritesFiles { get; set; }

    [Parameter]
    public bool Disabled { get; set; }

    /// <summary>
    /// The margins of the frame: by default those for its place below a row of the tool selection.
    /// </summary>
    [Parameter]
    public string Class { get; set; } = "ml-2 mt-1";

    [Inject]
    private ToolRegistry ToolRegistry { get; init; } = null!;

    [Inject]
    private ToolSettingsService ToolSettingsService { get; init; } = null!;

    [Inject]
    private RustService RustService { get; init; } = null!;

    [Inject]
    private RuntimeInfoResponse RuntimeInfo { get; init; }

    private FilesToolSettings settings = FilesToolSettings.Read(new Dictionary<string, string>());
    private FileWritingSettings writingSettings = FileWritingSettings.Read(new Dictionary<string, string>());
    private FileSearchRootSet roots = FileSearchRootSet.EMPTY;

    /// <summary>
    /// The folder into which the AI writes in every chat, as a full path; null when there is none on this computer.
    /// </summary>
    private string? writeFolderPath;

    /// <summary>
    /// Whether folders are being added right now, from the folder dialog or from a drop.
    /// </summary>
    /// <remarks>
    /// One addition at a time: each one starts from the folders the chat had before it, so a second one
    /// in flight would lose the folders of the first.
    /// </remarks>
    private bool isAddingFolders;

    protected override async Task OnInitializedAsync()
    {
        this.ApplyFilters([], [ Event.CONFIGURATION_CHANGED ]);
        await base.OnInitializedAsync();
        await this.LoadSettingsAsync();
    }

    protected override void OnParametersSet()
    {
        this.CheckFolders();
        base.OnParametersSet();
    }

    private async Task LoadSettingsAsync()
    {
        this.settings = await FilesToolSettings.LoadAsync(this.ToolRegistry, this.ToolSettingsService);
        this.writingSettings = await FileWritingSettings.LoadAsync(this.ToolSettingsService);
    }

    /// <summary>
    /// Whether the list says where the AI reads: also while none of the tools is selected, since the folders stay with
    /// the chat and count again once the user selects them.
    /// </summary>
    private bool ShowsReading => this.ReadsFiles || !this.WritesFiles;

    /// <summary>
    /// What the AI searches in this chat, in one sentence or two.
    /// </summary>
    /// <remarks>
    /// The fixed folders of the settings are named by the folders they stand for on this computer, as the settings
    /// show them, unless the home folder is the only one, as by default.
    /// </remarks>
    private string ReadingExplanation
    {
        get
        {
            if (this.settings.FixedFolders.Count == 0)
            {
                return this.Folders.Count == 0
                    ? TA("The settings of 'Find & Read Files' allow only the folders you choose here. Add a folder so that the AI can find and read files.")
                    : T("The AI finds and reads files only in the folders below.");
            }

            if (this.settings.SearchesOnlyTheHomeFolder)
            {
                return this.Folders.Count == 0
                    ? TA("The AI finds and reads files in your home folder. Add a folder to reach beyond it as well, such as another drive.")
                    : TA("The AI finds and reads files in your home folder and the folders below.");
            }

            var fixedFolders = string.Join(", ", FolderList.Resolve(this.settings.FixedFolders, FolderList.HomeFolder).Select(folder => folder.FullPath ?? folder.Text));
            return this.Folders.Count == 0
                ? string.Format(TA("The AI finds and reads files in the fixed folders from the settings of 'Find & Read Files': {0}. Add a folder to reach another one as well."), fixedFolders)
                : string.Format(T("The AI finds and reads files in the folders below and in the fixed folders from the settings of 'Find & Read Files': {0}."), fixedFolders);
        }
    }

    /// <summary>
    /// Where the AI writes files in this chat, in one sentence or two.
    /// </summary>
    private string WritingExplanation
    {
        get
        {
            if (this.writeFolderPath is not null)
            {
                return this.Folders.Count == 0
                    ? string.Format(TA("The AI writes files into the folder '{0}'. Add a folder to let it write there as well."), this.writeFolderPath)
                    : string.Format(T("The AI writes files into the folders below and into the folder '{0}'."), this.writeFolderPath);
            }

            if (this.Folders.Count > 0)
                return T("The AI writes files only into the folders below.");

            return this.RuntimeInfo.LinuxPackageType is LinuxPackageType.FLATPAK
                ? TA("The AI cannot write files yet, because as a Flatpak, AI Studio may write only into folders you choose through the folder dialog. Add a folder for the files.")
                : TA("The AI cannot write files yet, because there is no folder for new files. Add a folder for them.");
        }
    }

    /// <summary>
    /// Finds out which folders the tools can reach right now, as they will when they run.
    /// </summary>
    private void CheckFolders()
    {
        var homeFolder = FolderList.HomeFolder;
        this.roots = FilesRoots.Resolve(this.settings, this.Folders, homeFolder);
        this.writeFolderPath = FileWritingAccess.ResolveRoots(this.writingSettings, this.Folders, homeFolder, WriteFolder.DefaultPath(this.RuntimeInfo.LinuxPackageType)).WriteFolder?.FolderPath;
    }

    /// <summary>
    /// Why the tools cannot reach a folder right now, or null when they can.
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

    /// <summary>
    /// Whether the user cannot add folders right now: while the chat runs, or while an addition is in flight.
    /// </summary>
    private bool CannotAddFolders() => this.Disabled || this.isAddingFolders;

    private string FolderDialogTitle => (this.ShowsReading, this.WritesFiles) switch
    {
        (true, true) => T("Select a folder in which the AI may find, read, and write files"),
        (false, true) => T("Select a folder into which the AI may write files"),
        _ => T("Select a folder whose files the AI may find and read"),
    };

    private async Task SelectFolderAsync()
    {
        if (this.CannotAddFolders())
            return;

        this.isAddingFolders = true;
        try
        {
            var response = await this.RustService.SelectDirectory(this.FolderDialogTitle, this.Folders.Count > 0 ? this.Folders[^1] : null);
            if (response.UserCancelled)
                return;

            await this.AddFoldersAsync([response.SelectedDirectory]);
        }
        finally
        {
            this.isAddingFolders = false;
        }
    }

    /// <summary>
    /// Adds the folders the user dropped onto the list.
    /// </summary>
    /// <remarks>
    /// Only folders belong here. A dropped file would reach ChatSearchFolders.Add otherwise, which
    /// refuses it as a folder it cannot find, so the user hears what they dropped instead. The drop zone
    /// asked CannotAddFolders before it handed the paths over.
    /// </remarks>
    /// <param name="paths">The dropped paths, in the order the runtime delivered them.</param>
    private async Task PathsDroppedAsync(List<string> paths)
    {
        this.isAddingFolders = true;
        try
        {
            if (!paths.All(Directory.Exists))
                await this.MessageBus.SendWarning(new(AppIcons.WARNING, DroppedFolder.WarningFor(paths)));

            var folders = paths.Where(Directory.Exists).ToList();
            if (folders.Count > 0)
                await this.AddFoldersAsync(folders);
        }
        finally
        {
            this.isAddingFolders = false;
        }
    }

    /// <summary>
    /// Adds folders to the chat, as far as the tools may use them, and tells the user what became of each.
    /// </summary>
    /// <param name="newFolders">The folders to add, in the order the user chose them.</param>
    private async Task AddFoldersAsync(IReadOnlyList<string> newFolders)
    {
        // The exclusion list may have changed since the list was shown:
        await this.LoadSettingsAsync();
        var additions = ChatSearchFolders.Add(this.Folders, newFolders, FolderList.HomeFolder, this.settings.Exclusions);
        await ChatSearchFolderNotices.ReportAsync(this.MessageBus, additions);
        if (additions.Added.Count > 0)
            await this.FoldersChanged.InvokeAsync([..additions.Folders]);
    }

    private async Task RemoveFolderAsync(string folder) => await this.FoldersChanged.InvokeAsync([..this.Folders.Where(chosenFolder => !string.Equals(chosenFolder, folder, StringComparison.Ordinal))]);

    protected override async Task ProcessIncomingMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data) where T : default
    {
        switch (triggeredEvent)
        {
            // The folders of the settings or the exclusion list may have changed:
            case Event.CONFIGURATION_CHANGED:
                await this.LoadSettingsAsync();
                this.CheckFolders();
                await this.InvokeAsync(this.StateHasChanged);
                break;
        }
    }
}