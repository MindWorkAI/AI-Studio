using AIStudio.Chat;
using AIStudio.Dialogs;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.AIJobs;
using AIStudio.Tools.Imports;
using AIStudio.Tools.Media;
using AIStudio.Tools.Services;

using Microsoft.AspNetCore.Components;

using DialogOptions = AIStudio.Dialogs.DialogOptions;

namespace AIStudio.Components;

public partial class Workspaces : MSGComponentBase
{
    [Inject]
    private IDialogService DialogService { get; init; } = null!;
    
    [Inject]
    private ILogger<Workspaces> Logger { get; init; } = null!;

    [Inject]
    private AIJobService AIJobService { get; init; } = null!;

    [Inject]
    private MediaTranscriptionService MediaTranscriptionService { get; init; } = null!;
    
    [Parameter]
    public ChatThread? CurrentChatThread { get; set; }
    
    [Parameter]
    public EventCallback<ChatThread> CurrentChatThreadChanged { get; set; }

    /// <summary>
    /// Asks the page to start a new chat in the workspace with the given ID.
    /// </summary>
    /// <remarks>
    /// The page hands the request to its chat component. A message on the bus would not do: the bus
    /// also serves the chat components of windows which were reloaded long ago, and each of them would
    /// start a chat of its own, storing what it still holds on its way.
    /// </remarks>
    [Parameter]
    public EventCallback<Guid> StartNewChatRequested { get; set; }

    [Parameter]
    public bool ExpandRootNodes { get; set; } = true;

    [Parameter]
    public bool SearchVisible { get; set; }

    [Parameter]
    public EventCallback<bool> SearchVisibleChanged { get; set; }

    private const Placement WORKSPACE_ITEM_TOOLTIP_PLACEMENT = Placement.Bottom;
    private readonly SemaphoreSlim treeLoadingSemaphore = new(1, 1);
    private readonly List<TreeItemData<ITreeItem>> treeItems = [];
    private readonly HashSet<Guid> loadingWorkspaceChatLists = [];

    private CancellationTokenSource? prefetchCancellationTokenSource;
    private CancellationTokenSource? searchCancellationTokenSource;
    private bool isInitialLoading = true;
    private bool isDisposed;
    private bool includeThreadContents;
    private bool isSearchRunning;
    private string searchText = string.Empty;
    private long searchRevision;
    
    #region Overrides of ComponentBase

    protected override async Task OnInitializedAsync()
    {
        this.MediaTranscriptionService.StateChanged += this.OnMediaImportStateChanged;
        await base.OnInitializedAsync();
        this.ApplyFilters([], [ Event.AI_JOB_CHANGED, Event.AI_JOB_FINISHED, Event.CHAT_GENERATION_CHANGED, Event.WORKSPACE_CREATED ]);
        this.LoadTreeItemsAsync(startPrefetch: true).Observe($"{nameof(Workspaces)}: loading the workspace tree");
    }

    #endregion

    private async Task LoadTreeItemsAsync(bool startPrefetch = true, bool forceReload = false)
    {
        var shouldRunSearch = false;
        await this.treeLoadingSemaphore.WaitAsync();
        try
        {
            if (this.isDisposed)
                return;

            if (forceReload)
                await WorkspaceBehaviour.ForceReloadWorkspaceTreeAsync();

            var snapshot = await WorkspaceBehaviour.GetOrLoadWorkspaceTreeShellAsync();
            if (this.HasSearchQuery)
                shouldRunSearch = true;
            else
                this.BuildTreeItems(snapshot);

            this.isInitialLoading = false;
        }
        finally
        {
            this.treeLoadingSemaphore.Release();
        }

        if (shouldRunSearch)
            await this.SearchWorkspaceItemsAsync();
        else
            await this.SafeStateHasChanged();

        if (startPrefetch)
            await this.StartPrefetchAsync();
    }

    private bool HasSearchQuery => this.SearchVisible && !string.IsNullOrWhiteSpace(this.searchText);

    private string SearchPlaceholder => this.includeThreadContents ? T("Search chat names and contents") : T("Search chat names");

    private string GetAddChatToWorkspaceTooltip(string workspaceName) => string.Format(T("Start a new chat in workspace '{0}'"), workspaceName);

    private async Task<Func<string?, string?>> CreateWorkspaceNameValidationAsync(Guid excludedWorkspaceId = default, string? originalWorkspaceName = null)
    {
        var snapshot = await WorkspaceBehaviour.GetOrLoadWorkspaceTreeShellAsync();
        return workspaceName =>
        {
            var normalizedWorkspaceName = WorkspaceBehaviour.NormalizeWorkspaceName(workspaceName ?? string.Empty);
            if (string.IsNullOrWhiteSpace(normalizedWorkspaceName))
                return null;

            if (!string.IsNullOrWhiteSpace(originalWorkspaceName) &&
                string.Equals(WorkspaceBehaviour.NormalizeWorkspaceName(originalWorkspaceName), normalizedWorkspaceName, StringComparison.OrdinalIgnoreCase))
                return null;

            var nameExists = snapshot.Workspaces.Any(workspace =>
                workspace.WorkspaceId != excludedWorkspaceId &&
                string.Equals(WorkspaceBehaviour.NormalizeWorkspaceName(workspace.Name), normalizedWorkspaceName, StringComparison.OrdinalIgnoreCase));

            return nameExists ? TA("There is already a workspace with this name. Please choose a different name.") : null;
        };
    }

    private void BuildTreeItems(WorkspaceTreeCacheSnapshot snapshot)
    {
        this.treeItems.Clear();

        var workspaceChildren = new List<TreeItemData<ITreeItem>>();
        foreach (var workspace in snapshot.Workspaces)
            workspaceChildren.Add(this.CreateWorkspaceTreeItem(workspace));

        workspaceChildren.Add(new TreeItemData<ITreeItem>
        {
            Expandable = false,
            Value = new TreeButton(WorkspaceBranch.WORKSPACES, 1, T("Add workspace"), AppIcons.ADD_WORKSPACE, this.AddWorkspaceAsync),
        });

        this.treeItems.Add(new TreeItemData<ITreeItem>
        {
            Expanded = this.ExpandRootNodes,
            Expandable = true,
            Value = new TreeItemData
            {
                Depth = 0,
                Branch = WorkspaceBranch.WORKSPACES,
                Text = T("Workspaces"),
                Icon = AppIcons.FOLDER,
                Expandable = true,
                Path = "root",
                Children = workspaceChildren,
            },
        });
        
        this.treeItems.Add(new TreeItemData<ITreeItem>
        {
            Expandable = false,
            Value = new TreeDivider(),
        });
        
        var temporaryChatsChildren = new List<TreeItemData<ITreeItem>>();
        foreach (var temporaryChat in snapshot.TemporaryChats.OrderByDescending(x => x.LastEditTime))
            temporaryChatsChildren.Add(this.CreateChatTreeItem(temporaryChat, WorkspaceBranch.TEMPORARY_CHATS, depth: 1, icon: AppIcons.TEMPORARY_CHAT));

        this.treeItems.Add(new TreeItemData<ITreeItem>
        {
            Expanded = this.ExpandRootNodes,
            Expandable = true,
            Value = new TreeItemData
            {
                Depth = 0,
                Branch = WorkspaceBranch.TEMPORARY_CHATS,
                Text = T("Disappearing Chats"),
                Icon = AppIcons.TEMPORARY_CHAT,
                Expandable = true,
                Path = "temp",
                Children = temporaryChatsChildren,
            },
        });
    }

    private TreeItemData<ITreeItem> CreateWorkspaceTreeItem(WorkspaceTreeWorkspace workspace)
    {
        var children = new List<TreeItemData<ITreeItem>>();
        if (workspace.ChatsLoaded)
        {
            foreach (var workspaceChat in workspace.Chats.OrderByDescending(x => x.LastEditTime))
                children.Add(this.CreateChatTreeItem(workspaceChat, WorkspaceBranch.WORKSPACES, depth: 2, icon: AppIcons.CHAT));
        }
        else if (this.loadingWorkspaceChatLists.Contains(workspace.WorkspaceId))
            children.AddRange(this.CreateLoadingRows(workspace.WorkspacePath));

        children.Add(new TreeItemData<ITreeItem>
        {
            Expandable = false,
            Value = new TreeButton(WorkspaceBranch.WORKSPACES, 2, T("Add chat"), AppIcons.NEW_CHAT, () => this.AddChatAsync(workspace.WorkspacePath)),
        });

        return new TreeItemData<ITreeItem>
        {
            Expandable = true,
            Value = new TreeItemData
            {
                Type = TreeItemType.WORKSPACE,
                Depth = 1,
                Branch = WorkspaceBranch.WORKSPACES,
                Text = workspace.Name,
                Icon = AppIcons.WORKSPACE,
                Expandable = true,
                Path = workspace.WorkspacePath,
                Children = children,
            },
        };
    }

    private IReadOnlyCollection<TreeItemData<ITreeItem>> CreateLoadingRows(string workspacePath)
    {
        return
        [
            this.CreateLoadingTreeItem(workspacePath, "loading_1"),
            this.CreateLoadingTreeItem(workspacePath, "loading_2"),
            this.CreateLoadingTreeItem(workspacePath, "loading_3"),
        ];
    }

    private TreeItemData<ITreeItem> CreateLoadingTreeItem(string workspacePath, string suffix)
    {
        return new TreeItemData<ITreeItem>
        {
            Expandable = false,
            Value = new TreeItemData
            {
                Type = TreeItemType.LOADING,
                Depth = 2,
                Branch = WorkspaceBranch.WORKSPACES,
                Text = T("Loading chats..."),
                Icon = AppIcons.PENDING,
                Expandable = false,
                Path = Path.Join(workspacePath, suffix),
            },
        };
    }

    private TreeItemData<ITreeItem> CreateChatTreeItem(WorkspaceTreeChat chat, WorkspaceBranch branch, int depth, string icon)
    {
        return new TreeItemData<ITreeItem>
        {
            Expandable = false,
            Value = new TreeItemData
            {
                Type = TreeItemType.CHAT,
                Depth = depth,
                Branch = branch,
                Text = chat.Name,
                Icon = icon,
                DefaultIcon = icon,
                Expandable = false,
                Path = chat.ChatPath,
                ChatId = chat.ChatId,
                WorkspaceId = chat.WorkspaceId,
                LastEditTime = chat.LastEditTime,
            },
        };
    }

    private void BuildSearchTreeItems(WorkspaceSearchSnapshot snapshot)
    {
        this.treeItems.Clear();

        if (snapshot.Workspaces.Count == 0 && snapshot.TemporaryChats.Count == 0)
        {
            this.treeItems.Add(new TreeItemData<ITreeItem>
            {
                Expandable = false,
                Value = new TreeItemData
                {
                    Depth = 0,
                    Branch = WorkspaceBranch.NONE,
                    Text = T("No chats found"),
                    Icon = AppIcons.SEARCH_NO_RESULTS,
                    Expandable = false,
                    Path = "search_empty",
                },
            });

            return;
        }

        if (snapshot.Workspaces.Count > 0)
        {
            var workspaceChildren = new List<TreeItemData<ITreeItem>>();
            foreach (var workspace in snapshot.Workspaces)
                workspaceChildren.Add(this.CreateSearchWorkspaceTreeItem(workspace));

            this.treeItems.Add(new TreeItemData<ITreeItem>
            {
                Expanded = true,
                Expandable = true,
                Value = new TreeItemData
                {
                    Depth = 0,
                    Branch = WorkspaceBranch.WORKSPACES,
                    Text = T("Workspaces"),
                    Icon = AppIcons.FOLDER,
                    Expandable = true,
                    Path = "search_workspaces",
                    Children = workspaceChildren,
                },
            });
        }

        if (snapshot.Workspaces.Count > 0 && snapshot.TemporaryChats.Count > 0)
        {
            this.treeItems.Add(new TreeItemData<ITreeItem>
            {
                Expandable = false,
                Value = new TreeDivider(),
            });
        }

        if (snapshot.TemporaryChats.Count > 0)
        {
            var temporaryChatsChildren = new List<TreeItemData<ITreeItem>>();
            foreach (var temporaryChat in snapshot.TemporaryChats)
                temporaryChatsChildren.Add(this.CreateChatTreeItem(temporaryChat.Chat, WorkspaceBranch.TEMPORARY_CHATS, depth: 1, icon: AppIcons.TEMPORARY_CHAT));

            this.treeItems.Add(new TreeItemData<ITreeItem>
            {
                Expanded = true,
                Expandable = true,
                Value = new TreeItemData
                {
                    Depth = 0,
                    Branch = WorkspaceBranch.TEMPORARY_CHATS,
                    Text = T("Disappearing Chats"),
                    Icon = AppIcons.TEMPORARY_CHAT,
                    Expandable = true,
                    Path = "search_temp",
                    Children = temporaryChatsChildren,
                },
            });
        }
    }

    private TreeItemData<ITreeItem> CreateSearchWorkspaceTreeItem(WorkspaceSearchWorkspace workspace)
    {
        var children = new List<TreeItemData<ITreeItem>>();
        foreach (var chat in workspace.Chats)
            children.Add(this.CreateChatTreeItem(chat.Chat, WorkspaceBranch.WORKSPACES, depth: 2, icon: AppIcons.CHAT));

        return new TreeItemData<ITreeItem>
        {
            Expanded = true,
            Expandable = true,
            Value = new TreeItemData
            {
                Type = TreeItemType.WORKSPACE,
                Depth = 1,
                Branch = WorkspaceBranch.WORKSPACES,
                Text = workspace.Name,
                Icon = AppIcons.WORKSPACE,
                Expandable = true,
                Path = workspace.WorkspacePath,
                Children = children,
            },
        };
    }

    private string GetTreeItemIcon(TreeItemData treeItem)
    {
        if (treeItem.Type is not TreeItemType.CHAT)
            return treeItem.Icon;

        var defaultIcon = string.IsNullOrWhiteSpace(treeItem.DefaultIcon) ? treeItem.Icon : treeItem.DefaultIcon;
        return this.GetChatTreeIcon(treeItem.ChatId, defaultIcon);
    }

    private bool IsChatTreeItemBusy(TreeItemData treeItem)
    {
        return treeItem.Type is TreeItemType.CHAT && this.IsChatBusy(treeItem.ChatId);
    }

    /// <summary>
    /// Whether an answer is being written for the given chat, or a transcript is being made for it.
    /// </summary>
    /// <param name="chatId">The chat to check.</param>
    private bool IsChatBusy(Guid chatId) => this.AIJobService.IsChatGenerationActive(chatId) || this.MediaTranscriptionService.IsBusy(ImportOwner.ForChat(chatId));

    private string GetChatTreeItemTextStyle(TreeItemData treeItem)
    {
        var status = this.MediaTranscriptionService.GetSnapshot(ImportOwner.ForChat(treeItem.ChatId))?.Status;
        var color = status switch
        {
            MediaImportStatus.QUEUED or MediaImportStatus.RUNNING or MediaImportStatus.CANCELING => " color: var(--mud-palette-info);",
            MediaImportStatus.SUCCEEDED => " color: var(--mud-palette-success);",
            MediaImportStatus.WARNING => " color: var(--mud-palette-warning);",
            MediaImportStatus.FAILED => " color: var(--mud-palette-error);",
            MediaImportStatus.CANCELLED => " color: var(--mud-palette-warning);",
            _ => string.Empty,
        };
        
        var weight = this.IsCurrentChatTreeItem(treeItem) ? " font-weight: 700;" : string.Empty;
        return $"justify-self: start;{weight}{color}";
    }

    private bool IsCurrentChatTreeItem(TreeItemData treeItem)
    {
        return treeItem.Type is TreeItemType.CHAT
               && this.CurrentChatThread is not null
               && treeItem.ChatId == this.CurrentChatThread.ChatId
               && treeItem.WorkspaceId == this.CurrentChatThread.WorkspaceId;
    }

    private string GetChatTreeIcon(Guid chatId, string defaultIcon)
    {
        var mediaStatus = this.MediaTranscriptionService.GetSnapshot(ImportOwner.ForChat(chatId))?.Status;
        if (mediaStatus is not null)
        {
            return mediaStatus switch
            {
                MediaImportStatus.QUEUED => AppIcons.PENDING,
                MediaImportStatus.RUNNING or MediaImportStatus.CANCELING => AppIcons.RUNNING,
                MediaImportStatus.SUCCEEDED => AppIcons.SUCCESS,
                MediaImportStatus.WARNING => AppIcons.WARNING,
                MediaImportStatus.FAILED => AppIcons.ERROR,
                MediaImportStatus.CANCELLED => AppIcons.CANCELED,
                
                _ => defaultIcon,
            };
        }

        var snapshot = this.AIJobService.TryGetChatSnapshot(chatId);
        if (snapshot is null || !snapshot.IsActive)
            return defaultIcon;

        return snapshot.Status switch
        {
            AIJobStatus.WAITING_FOR_REMOTE => AppIcons.PENDING,
            AIJobStatus.RUNNING => AppIcons.RUNNING,
            AIJobStatus.WAITING_FOR_APPROVAL => AppIcons.TOOL_CALL_AWAITS_CONFIRMATION,
            _ => defaultIcon,
        };
    }

    /// <summary>
    /// Colors the icon of a chat red when its media transcription failed, like every other error icon, and orange when
    /// it waits for the user to confirm a tool call, so it stands out in the list.
    /// </summary>
    /// <param name="treeItem">The chat in the tree.</param>
    private Color GetChatTreeIconColor(TreeItemData treeItem)
    {
        // The icon shows the media transcription before the AI job, see GetChatTreeIcon, so the color does as well:
        var mediaStatus = this.MediaTranscriptionService.GetSnapshot(ImportOwner.ForChat(treeItem.ChatId))?.Status;
        if (mediaStatus is not null)
            return mediaStatus is MediaImportStatus.FAILED ? Color.Error : Color.Default;

        return this.AIJobService.TryGetChatSnapshot(treeItem.ChatId)?.Status is AIJobStatus.WAITING_FOR_APPROVAL ? Color.Warning : Color.Default;
    }

    private void OnMediaImportStateChanged(ImportOwner owner)
    {
        if (owner.Kind is ImportOwnerKind.CHAT)
            this.SafeStateHasChanged().Observe($"{nameof(Workspaces)}: rendering a media import change");
    }

    private async Task SafeStateHasChanged()
    {
        if (this.isDisposed)
            return;

        await this.InvokeAsync(this.StateHasChanged);
    }

    private async Task StartPrefetchAsync()
    {
        if (this.prefetchCancellationTokenSource is not null)
        {
            await this.prefetchCancellationTokenSource.CancelAsync();
            this.prefetchCancellationTokenSource.Dispose();
        }

        this.prefetchCancellationTokenSource = new CancellationTokenSource();
        await this.PrefetchWorkspaceChatsAsync(this.prefetchCancellationTokenSource.Token);
    }

    private async Task PrefetchWorkspaceChatsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await WorkspaceBehaviour.TryPrefetchRemainingChatsAsync(async _ =>
            {
                if (this.isDisposed || cancellationToken.IsCancellationRequested)
                    return;

                await this.LoadTreeItemsAsync(startPrefetch: false);
            }, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Expected when the component is hidden or disposed.
        }
        catch (Exception ex)
        {
            this.Logger.LogWarning(ex, "Failed while prefetching workspace chats.");
        }
    }

    public async Task ToggleSearchAsync()
    {
        var searchVisible = !this.SearchVisible;
        this.SearchVisible = searchVisible;
        await this.SearchVisibleChanged.InvokeAsync(searchVisible);

        if (this.SearchVisible)
        {
            await this.SafeStateHasChanged();
            return;
        }

        await this.CancelSearchAsync();
        this.searchText = string.Empty;
        this.isSearchRunning = false;
        await this.LoadTreeItemsAsync(startPrefetch: false);
    }

    private async Task CancelSearchAsync()
    {
        this.searchRevision++;
        if (this.searchCancellationTokenSource is not null)
        {
            await this.searchCancellationTokenSource.CancelAsync();
            this.searchCancellationTokenSource.Dispose();
            this.searchCancellationTokenSource = null;
        }
    }

    private async Task OnSearchTextChanged(string? value)
    {
        this.searchText = value ?? string.Empty;
        if (string.IsNullOrWhiteSpace(this.searchText))
        {
            await this.CancelSearchAsync();
            this.isSearchRunning = false;
            await this.LoadTreeItemsAsync(startPrefetch: false);
            return;
        }

        await this.SearchWorkspaceItemsAsync();
    }

    private async Task IncludeThreadContentsChanged(bool value)
    {
        this.includeThreadContents = value;
        if (this.HasSearchQuery)
            await this.SearchWorkspaceItemsAsync();
    }

    private async Task ClearSearchAsync()
    {
        this.searchText = string.Empty;
        await this.CancelSearchAsync();
        this.isSearchRunning = false;
        await this.LoadTreeItemsAsync(startPrefetch: false);
    }

    private async Task SearchWorkspaceItemsAsync()
    {
        await this.CancelSearchAsync();

        var text = this.searchText;
        if (string.IsNullOrWhiteSpace(text))
            return;

        this.searchCancellationTokenSource = new CancellationTokenSource();
        var token = this.searchCancellationTokenSource.Token;
        var revision = ++this.searchRevision;

        this.isSearchRunning = true;
        await this.SafeStateHasChanged();

        try
        {
            var snapshot = await WorkspaceBehaviour.SearchWorkspaceChatsAsync(text, this.includeThreadContents, token);
            if (this.isDisposed || token.IsCancellationRequested || revision != this.searchRevision)
                return;

            this.BuildSearchTreeItems(snapshot);
        }
        catch (OperationCanceledException)
        {
            // Expected when the user keeps typing or hides the search row.
        }
        catch (Exception ex)
        {
            this.Logger.LogWarning(ex, "Failed while searching workspace chats.");
            this.BuildSearchTreeItems(new([], []));
        }
        finally
        {
            if (revision == this.searchRevision)
            {
                this.isSearchRunning = false;
                await this.SafeStateHasChanged();
            }
        }
    }

    private async Task OnWorkspaceClicked(TreeItemData treeItem)
    {
        if (treeItem.Type is not TreeItemType.WORKSPACE)
            return;

        if (!Guid.TryParse(Path.GetFileName(treeItem.Path), out var workspaceId))
            return;

        await this.EnsureWorkspaceChatsLoadedAsync(workspaceId);
    }

    private async Task EnsureWorkspaceChatsLoadedAsync(Guid workspaceId)
    {
        var snapshot = await WorkspaceBehaviour.GetOrLoadWorkspaceTreeShellAsync();
        var hasWorkspace = false;
        var chatsLoaded = false;
        
        foreach (var workspace in snapshot.Workspaces)
        {
            if (workspace.WorkspaceId != workspaceId)
                continue;

            hasWorkspace = true;
            chatsLoaded = workspace.ChatsLoaded;
            break;
        }

        if (!hasWorkspace || chatsLoaded || !this.loadingWorkspaceChatLists.Add(workspaceId))
            return;

        await this.LoadTreeItemsAsync(startPrefetch: false);

        try
        {
            await WorkspaceBehaviour.GetWorkspaceChatsAsync(workspaceId);
        }
        finally
        {
            this.loadingWorkspaceChatLists.Remove(workspaceId);
        }

        await this.LoadTreeItemsAsync(startPrefetch: false);
    }

    public async Task ForceRefreshFromDiskAsync()
    {
        if (this.prefetchCancellationTokenSource is not null)
        {
            await this.prefetchCancellationTokenSource.CancelAsync();
            this.prefetchCancellationTokenSource.Dispose();
            this.prefetchCancellationTokenSource = null;
        }
        
        this.loadingWorkspaceChatLists.Clear();
        this.isInitialLoading = true;
        
        await this.SafeStateHasChanged();
        await this.LoadTreeItemsAsync(startPrefetch: true, forceReload: true);
    }

    public async Task StoreChatAsync(ChatThread chat, bool reloadTreeItems = false)
    {
        await WorkspaceBehaviour.StoreChatAsync(chat);
        
        if (reloadTreeItems)
            this.loadingWorkspaceChatLists.Clear();
        
        await this.LoadTreeItemsAsync(startPrefetch: false);
    }

    /// <summary>
    /// Copies the given chat, after asking the user for the name of the copy, and shows the copy in the tree.
    /// </summary>
    /// <param name="sourceChat">The chat to copy, as it stands in memory.</param>
    /// <returns>The persisted copy. Null when the user canceled the question, in which case nothing was copied.</returns>
    /// <remarks>
    /// Neither asks about unsaved changes nor opens the copy: which of both a caller needs depends
    /// on where the copy was asked for.
    /// </remarks>
    public async Task<ChatThread?> CopyChatAsync(ChatThread sourceChat)
    {
        var copy = await WorkspaceBehaviour.CopyChatAsync(this.DialogService, sourceChat);
        if (copy is not null)
            await this.LoadTreeItemsAsync(startPrefetch: false);

        return copy;
    }

    /// <summary>
    /// Copies the given chat under the given name, changes the copy before it is stored, and shows the copy in the tree.
    /// </summary>
    /// <remarks>
    /// For a caller which already knows the name, such as compressing a chat. Like
    /// CopyChatAsync(ChatThread), it neither asks about unsaved changes nor opens the copy.
    /// </remarks>
    /// <param name="sourceChat">The chat to copy, as it stands in memory.</param>
    /// <param name="name">The name of the copy.</param>
    /// <param name="reshape">Changes the copy before it is stored, see WorkspaceBehaviour.CopyChatAsync.</param>
    /// <returns>The persisted copy.</returns>
    public async Task<ChatThread> CopyChatAsync(ChatThread sourceChat, string name, Action<ChatThread> reshape)
    {
        var copy = await WorkspaceBehaviour.CopyChatAsync(sourceChat, name, reshape);
        await this.LoadTreeItemsAsync(startPrefetch: false);
        return copy;
    }

    private async Task<ChatThread?> LoadChatAsync(string? chatPath, bool switchToChat)
    {
        if (string.IsNullOrWhiteSpace(chatPath))
            return null;

        if (!Directory.Exists(chatPath))
            return null;
        
        if (switchToChat && await MessageBus.INSTANCE.SendMessageUseFirstResult<bool, bool>(this, Event.HAS_CHAT_UNSAVED_CHANGES))
        {
            var dialogParameters = new DialogParameters<ConfirmDialog>
            {
                { x => x.Message, TA("Are you sure you want to load another chat? All unsaved changes will be lost.") },
            };
            
            var dialogReference = await this.DialogService.ShowAsync<ConfirmDialog>(T("Load Chat"), dialogParameters, DialogOptions.FULLSCREEN);
            var dialogResult = await dialogReference.Result;
            if (dialogResult is null || dialogResult.Canceled)
                return null;
        }

        try
        {
            var result = await WorkspaceBehaviour.ReadChatAsync(chatPath);
            if (result.Status is ChatLoadStatus.UNREADABLE)
                await WorkspaceBehaviour.WarnAboutUnreadableChatAsync(chatPath, result.Exception);

            if (result.Chat is not { } storedChat)
                return null;

            var chat = this.AIJobService.TryGetLiveChatThread(storedChat.ChatId) ?? storedChat;
            if (switchToChat)
            {
                this.CurrentChatThread = chat;
                await this.CurrentChatThreadChanged.InvokeAsync(this.CurrentChatThread);
            }
            
            return chat;
        }
        catch (Exception e)
        {
            this.Logger.LogError($"Failed to load chat from '{chatPath}': {e.Message}");
        }
        
        return null;
    }

    /// <summary>Deletes the given chat and updates the tree, asking the user to confirm that beforehand.</summary>
    /// <param name="chatPath">Path of the chat to delete.</param>
    /// <param name="askForConfirmation">False skips the question. Only for callers who already asked.</param>
    /// <param name="unloadChat">Whether to take the chat out of the view when it is the one being shown.</param>
    /// <returns>True when the chat is gone, which includes it never having been there. False when it is still there.</returns>
    /// <remarks>
    /// The question itself comes from the workspace behaviour, so that it is worded in one place only.
    /// Callers who do more than deleting have to honor the return value: a chat that is busy is not
    /// deleted either, and then nothing about it may be reset.
    /// </remarks>
    public async Task<bool> DeleteChatAsync(string? chatPath, bool askForConfirmation = true, bool unloadChat = true)
    {
        // There is nothing left to delete, so the caller may go on:
        if (string.IsNullOrWhiteSpace(chatPath) || (await WorkspaceBehaviour.ReadChatAsync(chatPath)).Status is ChatLoadStatus.NOT_FOUND)
            return true;

        // The directory tells which chat it is, since AI Studio may be unable to read the chat itself:
        if (WorkspaceBehaviour.GetChatOfDirectory(chatPath) is not { } chat)
            return true;

        //
        // Deleting a chat while it is being worked on would pull the ground from under that work.
        // We check before asking: nobody should confirm something that cannot happen anyway.
        //
        var mediaOwner = ImportOwner.ForChat(chat.ChatId);
        if (this.AIJobService.IsChatGenerationActive(chat.ChatId) || this.MediaTranscriptionService.IsBusy(mediaOwner))
            return false;

        if (!await WorkspaceBehaviour.DeleteChatAsync(this.DialogService, chat.WorkspaceId, chat.ChatId, askForConfirmation))
            return false;

        this.MediaTranscriptionService.ClearOwnerState(mediaOwner);
        await this.LoadTreeItemsAsync(startPrefetch: false);
        
        if (unloadChat && this.CurrentChatThread?.ChatId == chat.ChatId)
        {
            this.CurrentChatThread = null;
            await this.CurrentChatThreadChanged.InvokeAsync(this.CurrentChatThread);
        }

        return true;
    }

    private async Task RenameChatAsync(string? chatPath)
    {
        var chat = await this.LoadChatAsync(chatPath, false);
        if (chat is null)
            return;

        if (this.AIJobService.IsChatGenerationActive(chat.ChatId))
            return;
        
        var dialogParameters = new DialogParameters<SingleInputDialog>
        {
            { x => x.Message, string.Format(TA("Please enter a new or edit the name for your chat '{0}':"), chat.Name) },
            { x => x.InputHeaderText, T("Chat Name") },
            { x => x.UserInput, chat.Name },
            { x => x.ConfirmText, T("Rename") },
            { x => x.ConfirmColor, Color.Info },
            { x => x.AllowEmptyInput, false },
            { x => x.EmptyInputErrorMessage, TA("Please enter a chat name.") },
        };
        
        var dialogReference = await this.DialogService.ShowAsync<SingleInputDialog>(T("Rename Chat"), dialogParameters, DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        if (dialogResult is null || dialogResult.Canceled)
            return;

        chat.Name = (dialogResult.Data as string)!;
        if (this.CurrentChatThread?.ChatId == chat.ChatId)
        {
            this.CurrentChatThread.Name = chat.Name;
            await this.CurrentChatThreadChanged.InvokeAsync(this.CurrentChatThread);
        }
        
        await WorkspaceBehaviour.StoreChatAsync(chat);
        await this.LoadTreeItemsAsync(startPrefetch: false);
    }

    /// <summary>
    /// Copies the chat behind the copy button of a tree item and opens the copy.
    /// </summary>
    /// <param name="chatPath">The directory of the chat to copy.</param>
    /// <remarks>
    /// The copy itself is done by CopyChatAsync, which the chat toolbar uses as well. What this
    /// handler adds is what only the tree needs: it finds the chat by its directory, and because it
    /// opens the copy afterward, it asks first when the chat open right now has unsaved changes.
    /// The chat toolbar asks nothing, since it copies the chat on the screen and keeps working in it.
    /// </remarks>
    private async Task CopyChatFromTreeAsync(string? chatPath)
    {
        var chat = await this.LoadChatAsync(chatPath, false);
        if (chat is null)
            return;

        var mediaOwner = ImportOwner.ForChat(chat.ChatId);
        if (this.AIJobService.IsChatGenerationActive(chat.ChatId) || this.MediaTranscriptionService.IsBusy(mediaOwner))
            return;

        //
        // Copying the chat which is open right now takes its in-memory state, so whatever the user
        // has not saved yet ends up in the copy while the original keeps the state it was stored
        // with. Copying any other chat replaces the open one, so its unsaved changes are gone.
        // Both outcomes are surprising enough to deserve their own wording.
        //
        var openChat = this.CurrentChatThread;
        var isCopyOfOpenChat = openChat is not null && openChat.ChatId == chat.ChatId;
        if (await MessageBus.INSTANCE.SendMessageUseFirstResult<bool, bool>(this, Event.HAS_CHAT_UNSAVED_CHANGES))
        {
            var dialogParameters = new DialogParameters<ConfirmDialog>
            {
                {
                    x => x.Message, isCopyOfOpenChat switch
                    {
                        true => TA("Do you want to copy this chat? Your unsaved changes move into the copy, and the original chat keeps the state it was last saved with."),
                        false => TA("Do you want to copy this chat? The copy is opened afterwards, so all unsaved changes of the chat you have open right now will be lost."),
                    }
                },
            };

            var dialogReference = await this.DialogService.ShowAsync<ConfirmDialog>(T("Copy Chat"), dialogParameters, DialogOptions.FULLSCREEN);
            var dialogResult = await dialogReference.Result;
            if (dialogResult is null || dialogResult.Canceled)
                return;
        }

        var sourceChat = isCopyOfOpenChat ? openChat! : chat;
        var copy = await this.CopyChatAsync(sourceChat);
        if (copy is null)
            return;

        this.CurrentChatThread = copy;
        await this.CurrentChatThreadChanged.InvokeAsync(this.CurrentChatThread);
    }

    private async Task RenameWorkspaceAsync(string? workspacePath)
    {
        if (workspacePath is null)
            return;
        
        var workspaceId = Guid.Parse(Path.GetFileName(workspacePath));
        var workspaceName = await WorkspaceBehaviour.LoadWorkspaceNameAsync(workspaceId);
        var dialogParameters = new DialogParameters<SingleInputDialog>
        {
            { x => x.Message, string.Format(TA("Please enter a new or edit the name for your workspace '{0}':"), workspaceName) },
            { x => x.InputHeaderText, T("Workspace Name") },
            { x => x.UserInput, workspaceName },
            { x => x.ConfirmText, T("Rename") },
            { x => x.ConfirmColor, Color.Info },
            { x => x.AllowEmptyInput, false },
            { x => x.EmptyInputErrorMessage, TA("Please enter a workspace name.") },
            { x => x.AdditionalValidation, await this.CreateWorkspaceNameValidationAsync(workspaceId, workspaceName) },
        };
        
        var dialogReference = await this.DialogService.ShowAsync<SingleInputDialog>(T("Rename Workspace"), dialogParameters, DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        if (dialogResult is null || dialogResult.Canceled)
            return;
        
        var alteredWorkspaceName = (dialogResult.Data as string)!;
        if (!await WorkspaceBehaviour.RenameWorkspaceAsync(workspaceId, alteredWorkspaceName))
            return;

        await this.SendMessage(Event.WORKSPACE_RENAMED, workspaceId);
        await this.LoadTreeItemsAsync(startPrefetch: false);
    }

    private async Task AddWorkspaceAsync()
    {
        var dialogParameters = new DialogParameters<SingleInputDialog>
        {
            { x => x.Message, TA("Please name your workspace:") },
            { x => x.InputHeaderText, T("Workspace Name") },
            { x => x.UserInput, string.Empty },
            { x => x.ConfirmText, T("Add workspace") },
            { x => x.ConfirmColor, Color.Info },
            { x => x.AllowEmptyInput, false },
            { x => x.EmptyInputErrorMessage, TA("Please enter a workspace name.") },
            { x => x.AdditionalValidation, await this.CreateWorkspaceNameValidationAsync() },
        };
        
        var dialogReference = await this.DialogService.ShowAsync<SingleInputDialog>(T("Add Workspace"), dialogParameters, DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        if (dialogResult is null || dialogResult.Canceled)
            return;
        
        var workspaceName = (dialogResult.Data as string)!;
        var result = await WorkspaceBehaviour.TryCreateWorkspaceAsync(workspaceName);
        if (!result.Success)
            return;
        
        await this.LoadTreeItemsAsync(startPrefetch: false);
    }

    private async Task DeleteWorkspaceAsync(string? workspacePath)
    {
        if (workspacePath is null)
            return;
        
        var workspaceId = Guid.Parse(Path.GetFileName(workspacePath));
        var workspaceName = await WorkspaceBehaviour.LoadWorkspaceNameAsync(workspaceId);
        
        //
        // Deleting a workspace while one of its chats is being worked on would pull the ground from
        // under that work. The button cannot tell, since the chats of a workspace may not be loaded
        // yet, so we check before asking: nobody should confirm something that cannot happen anyway.
        //
        var chatIds = this.ReadChatIdsOfWorkspace(workspaceId);
        if (chatIds.Any(this.IsChatBusy))
        {
            await this.WarnAboutBusyWorkspaceAsync(workspaceName);
            return;
        }

        var chatCount = Directory.EnumerateDirectories(workspacePath).Count();
        var dialogParameters = new DialogParameters<ConfirmDialog>
        {
            { x => x.Message, string.Format(TA("Are you sure you want to delete the workspace '{0}'? This will also delete {1} chat(s) in this workspace."), workspaceName, chatCount) },
        };
        
        var dialogReference = await this.DialogService.ShowAsync<ConfirmDialog>(T("Delete Workspace"), dialogParameters, DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        if (dialogResult is null || dialogResult.Canceled)
            return;
        
        if (!await WorkspaceBehaviour.DeleteWorkspaceAsync(workspaceId, this.IsChatBusy))
        {
            await this.WarnAboutBusyWorkspaceAsync(workspaceName);
            return;
        }

        foreach (var chatId in chatIds)
            this.MediaTranscriptionService.ClearOwnerState(ImportOwner.ForChat(chatId));

        await this.LoadTreeItemsAsync(startPrefetch: false);

        // The open chat went along with its workspace. Left on the screen, it would be stored again sooner or later:
        if (this.CurrentChatThread?.WorkspaceId == workspaceId)
        {
            this.CurrentChatThread = null;
            await this.CurrentChatThreadChanged.InvokeAsync(this.CurrentChatThread);
        }
    }

    /// <summary>
    /// Reads the chats of the given workspace, together with the open chat when it belongs there.
    /// </summary>
    /// <remarks>
    /// A new chat started in a workspace reaches the disk only with its first message. Until then, it
    /// is missing from the workspace on the disk, but it may already wait for a transcript.
    /// </remarks>
    /// <param name="workspaceId">The workspace to read.</param>
    private HashSet<Guid> ReadChatIdsOfWorkspace(Guid workspaceId)
    {
        var chatIds = WorkspaceBehaviour.ReadChatIdsOfWorkspace(workspaceId).ToHashSet();
        if (this.CurrentChatThread is { } openChat && openChat.WorkspaceId == workspaceId)
            chatIds.Add(openChat.ChatId);

        return chatIds;
    }

    private Task WarnAboutBusyWorkspaceAsync(string workspaceName) => MessageBus.INSTANCE.SendWarning(new(AppIcons.DELETE, string.Format(TA("The workspace '{0}' cannot be deleted while one of its chats is being answered or transcribed. Please try again once that is finished."), workspaceName)));
    
    /// <summary>
    /// Moves the given chat into another workspace and shows it there in the tree.
    /// </summary>
    /// <param name="chat">The chat to move. It gets the new workspace and the new paths of its attachments.</param>
    /// <param name="targetWorkspaceId">The workspace to move the chat into.</param>
    /// <remarks>
    /// Neither asks for the target workspace nor follows the chat in the chat view: both depend on
    /// where the move was asked for. Whoever moves a chat while this component exists goes through
    /// here, though, since the tree draws what it has built before and would otherwise keep showing
    /// the chat in its old place.<br/><br/>
    ///
    /// What the user did not save reaches the new place only while chats are stored automatically,
    /// see WorkspaceBehaviour.MoveChatAsync.
    /// </remarks>
    public async Task MoveChatAsync(ChatThread chat, Guid targetWorkspaceId)
    {
        await WorkspaceBehaviour.MoveChatAsync(chat, targetWorkspaceId, this.SettingsManager.ConfigurationData.Workspace.StorageBehavior is WorkspaceStorageBehavior.STORE_CHATS_AUTOMATICALLY);
        await this.LoadTreeItemsAsync(startPrefetch: false);
    }

    private async Task MoveChatFromTreeAsync(string? chatPath)
    {
        var storedChat = await this.LoadChatAsync(chatPath, false);
        if (storedChat is null)
            return;

        //
        // The open chat is the one which moves, just like with the button in the chat itself. The
        // copy from the disk lacks whatever is not stored yet, such as a message being edited, and
        // the chat would continue with that copy afterward. Whether that reaches the disk in the new
        // place depends on how chats are stored, see MoveChatAsync:
        //
        var chat = this.CurrentChatThread is { } openChat && openChat.ChatId == storedChat.ChatId ? openChat : storedChat;
        if (this.AIJobService.IsChatGenerationActive(chat.ChatId))
            return;
        
        var dialogParameters = new DialogParameters<WorkspaceSelectionDialog>
        {
            { x => x.Message, TA("Please select the workspace where you want to move the chat to.") },
            { x => x.SelectedWorkspace, chat.WorkspaceId },
            { x => x.ConfirmText, T("Move chat") },
        };
        
        var dialogReference = await this.DialogService.ShowAsync<WorkspaceSelectionDialog>(T("Move Chat to Workspace"), dialogParameters, DialogOptions.FULLSCREEN_MANUAL_ESCAPE);
        var dialogResult = await dialogReference.Result;
        if (dialogResult is null || dialogResult.Canceled)
            return;
        
        var workspaceId = dialogResult.Data is Guid id ? id : Guid.Empty;
        if (workspaceId == Guid.Empty)
            return;
        
        await this.MoveChatAsync(chat, workspaceId);
        if (ReferenceEquals(chat, this.CurrentChatThread))
            await this.CurrentChatThreadChanged.InvokeAsync(this.CurrentChatThread);
    }
    
    /// <summary>
    /// Asks the chat component to start a new chat in the given workspace.
    /// </summary>
    /// <param name="workspacePath">The directory of the workspace.</param>
    /// <remarks>
    /// The chat component starts the chat just like its own button for a new chat in the workspace:
    /// it asks about unsaved changes, applies the chat template with its data sources, tools, and
    /// example conversation, and stores the chat only once it has content. Until then, the chat is
    /// missing from the tree.
    /// </remarks>
    private async Task AddChatAsync(string workspacePath)
    {
        var workspaceId = Guid.Parse(Path.GetFileName(workspacePath));
        await this.StartNewChatRequested.InvokeAsync(workspaceId);
    }

    #region Overrides of MSGComponentBase

    protected override async Task ProcessIncomingMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data) where T : default
    {
        switch (triggeredEvent)
        {
            case Event.PLUGINS_RELOADED:
                await this.ForceRefreshFromDiskAsync();
                break;

            case Event.WORKSPACE_CREATED:
                await this.LoadTreeItemsAsync(startPrefetch: false);
                break;

            case Event.AI_JOB_CHANGED:
            case Event.AI_JOB_FINISHED:
            case Event.CHAT_GENERATION_CHANGED:
                await this.SafeStateHasChanged();
                break;
        }
    }

    protected override void DisposeResources()
    {
        this.MediaTranscriptionService.StateChanged -= this.OnMediaImportStateChanged;
        this.isDisposed = true;
        this.prefetchCancellationTokenSource?.Cancel();
        this.prefetchCancellationTokenSource?.Dispose();
        this.prefetchCancellationTokenSource = null;
        this.searchCancellationTokenSource?.Cancel();
        this.searchCancellationTokenSource?.Dispose();
        this.searchCancellationTokenSource = null;

        base.DisposeResources();
    }

    #endregion
}
