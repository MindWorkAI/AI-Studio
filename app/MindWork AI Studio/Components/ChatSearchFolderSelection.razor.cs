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
/// The folders stay with the chat, see ChatThread.Folders, and count for the tools which read files as well as for those
/// which write them, so one list serves both. It begins with the folders of the settings, which nobody can change here.
/// Behind them, each folder of the chat shows what the AI may do there, and whether the tools can reach it right now: a
/// folder on a drive which is not connected, or which the exclusion list leaves out, stays chosen and counts again once
/// it is back.
/// </remarks>
public partial class ChatSearchFolderSelection : MSGComponentBase
{
    /// <summary>
    /// The folders the user chose for the chat.
    /// </summary>
    [Parameter]
    public IReadOnlyList<ChatFolder> Folders { get; set; } = [];

    [Parameter]
    public EventCallback<List<ChatFolder>> FoldersChanged { get; set; }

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
    private DefaultWriteFolder DefaultWriteFolder { get; init; } = null!;

    private FilesToolSettings settings = FilesToolSettings.Read(new Dictionary<string, string>());
    private FileWritingSettings writingSettings = FileWritingSettings.Read(new Dictionary<string, string>());
    private FileSearchRootSet roots = FileSearchRootSet.EMPTY;
    private FileWriteRootSet writeRoots = FileWriteRootSet.EMPTY;

    /// <summary>
    /// The folders which the settings contribute to this chat, each with what the AI may do there.
    /// </summary>
    private IReadOnlyList<ChatFolder> foldersOfSettings = [];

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
    /// What the user has to do before the AI can work with files in this chat; null when it can.
    /// </summary>
    private string? Hint
    {
        get
        {
            if (this.WritesFiles && this.writeRoots.WritableRoots.Count == 0)
            {
                if (this.Folders.Any(folder => folder.Access is ChatFolderAccess.READ && this.GetIssue(folder.Path) is null))
                    return TA("The AI cannot write files yet. Let it write into one of the folders above, or add another one for the files.");

                return this.DefaultWriteFolder.LinuxPackageType is LinuxPackageType.FLATPAK
                    ? TA("The AI cannot write files yet, because as a Flatpak, AI Studio may write only into folders you choose through the folder dialog. Add a folder for the files.")
                    : TA("The AI cannot write files yet, because there is no folder for new files. Add a folder for them.");
            }

            return this.ShowsReading && this.writeRoots.KnownRoots.All(root => root.Kind is FileSearchRootKind.WRITE)
                ? TA("The AI cannot find or read files yet, because no folder is available. Add a folder which holds your files.")
                : null;
        }
    }

    /// <summary>
    /// Finds out which folders the tools can reach right now, as they will when they run.
    /// </summary>
    private void CheckFolders()
    {
        var homeFolder = FolderList.HomeFolder;
        this.roots = FilesRoots.Resolve(this.settings, this.Folders, homeFolder);
        this.writeRoots = FileWritingAccess.ResolveRoots(this.writingSettings, this.Folders, homeFolder, this.DefaultWriteFolder.FullPath);
        this.foldersOfSettings = this.writeRoots.FindFoldersOfSettings(this.ShowsReading, this.WritesFiles, this.Folders);
    }

    /// <summary>
    /// How the list names a folder: the home folder by what it is, since its name is only that of the user account.
    /// </summary>
    private string GetName(ChatFolder folder) => FolderList.HomeFolder is { } homeFolder && string.Equals(FileSearchRoots.NormalizeFolderPath(homeFolder), FileSearchRoots.NormalizeFolderPath(folder.Path), PathTools.COMPARISON)
        ? T("Home folder")
        : FileSearchRoots.NameOf(folder.Path);

    private string GetAccessName(ChatFolder folder) => folder.Access is ChatFolderAccess.READ_AND_WRITE ? T("Read & write") : T("Read");

    private static string GetAccessIcon(ChatFolder folder) => folder.Access is ChatFolderAccess.READ_AND_WRITE ? AppIcons.FOLDER_READ_AND_WRITE : AppIcons.FOLDER_READ_ONLY;

    private string GetAccessTooltip(ChatFolder folder) => folder.Access is ChatFolderAccess.READ_AND_WRITE
        ? TA("The AI may find and read the files in this folder and write files into it. Click here to let it only read them.")
        : TA("The AI may find and read the files in this folder, but not write into it. Click here to let it write files there as well.");

    /// <summary>
    /// Why the tools cannot reach a folder right now, or null when they can.
    /// </summary>
    /// <param name="folder">The path of the folder, as the chat keeps it.</param>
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
            var response = await this.RustService.SelectDirectory(this.FolderDialogTitle, this.Folders.Count > 0 ? this.Folders[^1].Path : null);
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
        var additions = ChatSearchFolders.Add(this.Folders, newFolders, ChatSearchFolders.DefaultAccess(this.WritesFiles), FolderList.HomeFolder, this.settings.Exclusions);
        await ChatSearchFolderNotices.ReportAsync(this.MessageBus, additions);
        if (additions.Added.Count > 0)
            await this.FoldersChanged.InvokeAsync([..additions.Folders]);
    }

    private async Task RemoveFolderAsync(ChatFolder folder) => await this.FoldersChanged.InvokeAsync([..this.Folders.Where(chosenFolder => chosenFolder != folder)]);

    private async Task ToggleAccessAsync(ChatFolder folder) => await this.FoldersChanged.InvokeAsync(ChatSearchFolders.ToggleAccess(this.Folders, folder));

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