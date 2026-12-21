using System.Text;
using System.Text.Json;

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

    [Inject]
    private ChatsInMemory ChatsInMemory { get; init; } = null!;

    [Inject]
    private IJSRuntime JsRuntime { get; init; } = null!;

    [Parameter]
    public ChatThread? CurrentChatThread { get; set; }
    
    [Parameter]
    public EventCallback<ChatThread> CurrentChatThreadChanged { get; set; }

    /// <summary>
    /// Asks the page to start a new chat in the workspace with the given ID, or outside of workspaces for
    /// Guid.Empty.
    /// </summary>
    /// <remarks>
    /// The page hands the request to its chat component. A message on the bus would not do: the bus
    /// also serves the chat components of windows which were reloaded long ago, and each of them would
    /// start a chat of its own, storing what it still holds on its way.
    /// </remarks>
    [Parameter]
    public EventCallback<Guid> StartNewChatRequested { get; set; }

    /// <summary>
    /// The search, whose field sits in the bar above the list and the chat. While it holds a text, the
    /// list shows only what it found, see <see cref="this.isShowingSearchResults"/>.
    /// </summary>
    [Parameter]
    public WorkspaceSearch? Search { get; set; }

    /// <summary>
    /// Whether the open chat holds changes the user did not save yet. While chats are saved by hand,
    /// the list shows that on the open chat, together with a button to save it.
    /// </summary>
    [Parameter]
    public ChatSaveState? SaveState { get; set; }

    /// <summary>
    /// Asks the page to save the open chat.
    /// </summary>
    /// <remarks>
    /// The page hands the request to its chat component, which saves the chat just like the save
    /// button of its toolbar does.
    /// </remarks>
    [Parameter]
    public EventCallback SaveChatRequested { get; set; }

    private const Placement WORKSPACE_ITEM_TOOLTIP_PLACEMENT = Placement.Bottom;

    /// <summary>
    /// The pause in typing after which the list also searches the contents of the chats.
    /// </summary>
    private static readonly TimeSpan CONTENT_SEARCH_DELAY = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Cuts a name which is too long for its row, instead of breaking it into several lines.
    /// </summary>
    private const string NAME_STYLE = "min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap;";

    /// <summary>
    /// The hover effect and pointer of a clickable list item. The lists are read-only, because the
    /// open chat is marked by the classes below rather than by a selection, and read-only lists
    /// may leave these out.
    /// </summary>
    private const string CLICKABLE_ITEM_CLASSES = "mud-list-item-clickable";

    /// <summary>
    /// The mark of the open chat: MudBlazor's own look of a selected item in the primary color, plus the
    /// class the list scrolls to. That class also gives the row its tint, see Workspaces.razor.css, since
    /// MudBlazor's tint is too faint to see and would hide the one of the current search result. The
    /// primary color reaches the icon of the row, while its name keeps the color of the text.
    /// </summary>
    private const string CURRENT_ITEM_CLASSES = "is-current mud-selected-item mud-primary-text";

    /// <summary>
    /// The class of the workspace of the open chat, expanded or not, which the list scrolls to when the
    /// user clicked that workspace in the path above the chat, see <see cref="this.RevealAsync"/>.
    /// </summary>
    private const string WORKSPACE_OF_CURRENT_CHAT_CLASS = "is-current-workspace";

    private readonly SemaphoreSlim treeLoadingSemaphore = new(1, 1);
    private readonly HashSet<Guid> loadingWorkspaceChatLists = [];
    private readonly HashSet<Guid> expandedWorkspaceIds = [];

    private IReadOnlyList<WorkspaceTreeWorkspace> workspaces = [];
    private IReadOnlyList<WorkspaceTreeChat> temporaryChats = [];

    /// <summary>
    /// Whether the list shows the workspaces, as it did when it was built last.
    /// </summary>
    /// <remarks>
    /// While workspaces are switched off, the list holds no workspace at all, so that neither the search
    /// nor stepping through its results finds one. The chats in the workspaces stay where they are.
    /// </remarks>
    private bool areWorkspacesShown = true;

    /// <summary>
    /// Whether a new chat can start in a workspace, which needs stored chats besides workspaces.
    /// </summary>
    private bool CanChatsGoIntoWorkspaces => this.SettingsManager.ConfigurationData.Workspace.CanChatsGoIntoWorkspaces;

    /// <summary>
    /// Whether the list shows what a search found.
    /// </summary>
    /// <remarks>
    /// The list then shows only the hits, as the lists of mail apps do: the chats found by their names or
    /// contents, and the workspaces which hold them or whose own names hold the words, see
    /// <see cref="this.WorkspacesShown"/>. Names mark the words, and a chat found inside shows the
    /// magnifier. A section without hits hides with its title. Differs from
    /// <see cref="this.HasSearchQuery"/> while the first step of a search still runs: the list then keeps
    /// showing what it showed before.
    /// </remarks>
    private bool isShowingSearchResults;

    /// <summary>
    /// The words of the search whose results the list shows, which the names mark.
    /// </summary>
    private IReadOnlyList<string> searchTerms = [];

    /// <summary>
    /// The workspaces which the search found by their own names.
    /// </summary>
    private readonly HashSet<Guid> nameMatchedWorkspaceIds = [];

    /// <summary>
    /// The chats which the search found, each by what it holds itself: its name, messages, attached files,
    /// and sources.
    /// </summary>
    private readonly HashSet<Guid> searchResultChatIds = [];

    /// <summary>
    /// For the chats which hold words of the search in their messages, sent or not, attached files, or sources, where
    /// they hold the first one, which shows when the pointer rests on the chat.
    /// </summary>
    private readonly Dictionary<Guid, IReadOnlyList<ChatSearchPassage>> chatPassages = [];

    /// <summary>
    /// The workspaces the user expanded or collapsed while the list shows the results of a search. This
    /// lasts until the search ends and leaves the state of the whole list alone.
    /// </summary>
    private readonly Dictionary<Guid, bool> searchExpandedWorkspaces = [];

    /// <summary>
    /// The workspaces which show all of their chats during a search, after the user asked for them below
    /// their hits, see <see cref="this.GetShowAllChatsLabel"/>. This lasts until the search ends.
    /// </summary>
    private readonly HashSet<Guid> searchShowAllWorkspaceIds = [];

    /// <summary>
    /// Whether the list still has to scroll to its top, since a search began to narrow it.
    /// </summary>
    private bool isScrollToListTopPending;

    /// <summary>
    /// Whether the search looked inside the chats as well, after their names. Only then may the list say
    /// that it found nothing: a chat may still hold the words in its messages.
    /// </summary>
    private bool hasSearchedContents;

    private ElementReference listElement;

    /// <summary>
    /// The markers right before the titles of the sections, where these titles sit while they do
    /// not stick to the top of the list.
    /// </summary>
    private ElementReference workspacesSectionStart;

    /// <inheritdoc cref="this.workspacesSectionStart"/>
    private ElementReference temporaryChatsSectionStart;

    /// <summary>
    /// The start of a section opened from its title, which the list reveals once it shows the content
    /// of the section, or null. See <see cref="this.TryRevealSectionAsync"/>.
    /// </summary>
    private ElementReference? sectionToReveal;

    /// <summary>
    /// Whether the script already watches which titles of the sections stick to the top of the list.
    /// </summary>
    private bool isWatchingStuckSections;

    /// <summary>
    /// The chat or workspace whose menu is open, or the empty ID.
    /// </summary>
    private Guid itemIdWithOpenMenu;

    /// <summary>
    /// The chat which was open when the list last looked, together with its workspace.
    /// </summary>
    private (Guid ChatId, Guid WorkspaceId) lastCurrentChat;

    /// <summary>
    /// Whether the list still has to scroll the open chat into view.
    /// </summary>
    private bool isScrollToCurrentChatPending;

    /// <summary>
    /// The part of the path above the chat which the list still has to show, once it drew that part, or
    /// null. See <see cref="this.RevealAsync"/>.
    /// </summary>
    private BreadcrumbPart? partToReveal;

    private CancellationTokenSource? prefetchCancellationTokenSource;
    private CancellationTokenSource? searchCancellationTokenSource;
    private bool isInitialLoading = true;
    private bool isDisposed;
    private long searchRevision;

    #region Overrides of ComponentBase

    protected override async Task OnInitializedAsync()
    {
        this.MediaTranscriptionService.StateChanged += this.OnMediaImportStateChanged;
        if (this.Search is not null)
            this.Search.TextChanged += this.OnSearchTextChanged;

        if (this.SaveState is not null)
            this.SaveState.Changed += this.OnSaveStateChanged;

        await base.OnInitializedAsync();
        this.ApplyFilters([], [ Event.AI_JOB_CHANGED, Event.AI_JOB_FINISHED, Event.CHAT_GENERATION_CHANGED, Event.WORKSPACE_CREATED, Event.CONFIGURATION_CHANGED ]);
        this.LoadTreeItemsAsync(startPrefetch: true).Observe($"{nameof(Workspaces)}: loading the workspace tree");
    }

    /// <summary>
    /// Follows the open chat: expands its workspace and has the list scroll to it.
    /// </summary>
    /// <remarks>
    /// Only a chat which differs from the last one counts, or the same chat in another workspace.
    /// Every other render leaves alone what the user expanded, collapsed, or scrolled to.
    /// </remarks>
    protected override async Task OnParametersSetAsync()
    {
        await base.OnParametersSetAsync();

        // Another open chat may or may not be among the hits of a search:
        this.PublishWhetherOpenChatIsListed();

        var currentChat = this.CurrentChatThread is { } chat ? (chat.ChatId, chat.WorkspaceId) : default;
        if (currentChat == this.lastCurrentChat)
            return;

        this.lastCurrentChat = currentChat;
        this.partToReveal = null;
        this.isScrollToCurrentChatPending = currentChat.ChatId != Guid.Empty;
        if (currentChat.WorkspaceId != Guid.Empty && this.expandedWorkspaceIds.Add(currentChat.WorkspaceId))
            await this.EnsureWorkspaceChatsLoadedAsync(currentChat.WorkspaceId);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await base.OnAfterRenderAsync(firstRender);

        //
        // A section opened from its title may unfold out of sight, above the visible part of the
        // list while its title sticks, or with its open chat further below. The script scrolls only
        // in these cases, so a section opened in plain sight leaves the list where it is:
        //
        if (this.sectionToReveal is { } sectionStart)
        {
            this.sectionToReveal = null;
            await this.TryRevealSectionAsync(sectionStart);
        }

        //
        // A part of the path above the chat which the user clicked shows once the list drew it: the
        // list may still be loading, or the workspace of the open chat its chats:
        //
        if (this.partToReveal is { } part && !this.isInitialLoading && this.IsCurrentChatMarked())
        {
            this.partToReveal = null;
            await this.RevealDrawnPartAsync(part);
        }

        //
        // Only a title which sticks, or whose section hides the open chat, does something on a click,
        // and only such a title takes the pointer. And a title carries the mark of the open chat while
        // that chat is out of sight above or below, as a collapsed one does. CSS can tell neither, so
        // the script marks such titles, as soon as the list exists:
        //
        if (!this.isWatchingStuckSections && !this.isInitialLoading)
        {
            this.isWatchingStuckSections = true;
            try
            {
                await this.JsRuntime.InvokeVoidAsync("watchStuckSections", this.listElement);
            }
            catch (JSDisconnectedException)
            {
                // Nobody is left to see the list.
            }
            catch (JSException ex)
            {
                this.Logger.LogWarning(ex, "Failed to watch the titles of the sections.");
            }
        }

        //
        // A search which begins to narrow the list starts at its top, where its first hits are. The first
        // section which shows scrolls into its usual place, as a click on its title does:
        //
        if (this.isScrollToListTopPending && !this.isInitialLoading)
        {
            this.isScrollToListTopPending = false;
            if (this.IsWorkspacesSectionShown)
                await this.TryRevealSectionAsync(this.workspacesSectionStart);
            else if (this.IsTemporaryChatsSectionShown)
                await this.TryRevealSectionAsync(this.temporaryChatsSectionStart);
        }

        //
        // The open chat may not be in the list yet: its workspace may still be loading, or the chat
        // is new and reaches the disk only with its first message. Until then, it stays pending.
        //
        if (!this.isScrollToCurrentChatPending || this.isInitialLoading || !this.IsCurrentChatMarked())
            return;

        this.isScrollToCurrentChatPending = false;

        //
        // Scrolling is a convenience. An exception from here would end the whole circuit, though,
        // and a browser which still runs a cached app.js from an older version lacks the function.
        //
        try
        {
            await this.JsRuntime.InvokeVoidAsync("scrollFirstMatchIntoView", this.listElement, ".is-current");
        }
        catch (JSDisconnectedException)
        {
            // Nobody is left to see the list.
        }
        catch (JSException ex)
        {
            this.Logger.LogWarning(ex, "Failed to scroll the open chat into view.");
        }
    }

    #endregion

    /// <summary>
    /// Loads the workspaces and chats into the list.
    /// </summary>
    /// <param name="startPrefetch">Whether to load the chats of all workspaces in the background afterward.</param>
    /// <param name="forceReload">Whether to read everything from the disk anew.</param>
    /// <param name="searchAgain">Whether a running search looks at the list anew, which may have changed under it.</param>
    private async Task LoadTreeItemsAsync(bool startPrefetch = true, bool forceReload = false, bool searchAgain = true)
    {
        await this.treeLoadingSemaphore.WaitAsync();
        try
        {
            if (this.isDisposed)
                return;

            if (forceReload)
                await WorkspaceBehaviour.ForceReloadWorkspaceTreeAsync();

            var snapshot = await WorkspaceBehaviour.GetOrLoadWorkspaceTreeShellAsync();
            this.BuildTreeItems(snapshot);
            this.isInitialLoading = false;
        }
        finally
        {
            this.treeLoadingSemaphore.Release();
        }

        await this.SafeStateHasChanged();

        //
        // The list changed under a running search, so the search runs anew. In the background, since
        // reading the contents of the chats may take a while, and whoever reloaded the list should
        // not wait for that:
        //
        if (searchAgain && this.HasSearchQuery)
            this.SearchAsync(isTyping: false).Observe($"{nameof(Workspaces)}: searching the chats anew");

        if (startPrefetch)
            await this.StartPrefetchAsync();
    }

    private bool HasSearchQuery => !string.IsNullOrWhiteSpace(this.Search?.Text);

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

            // A name from before the limit passes above as long as it stays as it is:
            if (WorkspaceBehaviour.CheckWorkspaceNameLength(normalizedWorkspaceName) is { } tooLong)
                return tooLong;

            var nameExists = snapshot.Workspaces.Any(workspace =>
                workspace.WorkspaceId != excludedWorkspaceId &&
                string.Equals(WorkspaceBehaviour.NormalizeWorkspaceName(workspace.Name), normalizedWorkspaceName, StringComparison.OrdinalIgnoreCase));

            return nameExists ? TA("There is already a workspace with this name. Please choose a different name.") : null;
        };
    }

    private void BuildTreeItems(WorkspaceTreeCacheSnapshot snapshot)
    {
        this.areWorkspacesShown = this.SettingsManager.ConfigurationData.Workspace.UsesWorkspaces;
        this.workspaces = !this.areWorkspacesShown ? [] : snapshot.Workspaces
            .Select(workspace => workspace with { Chats = WorkspaceTreeChat.InListOrder(workspace.Chats) })
            .ToList();

        this.temporaryChats = WorkspaceTreeChat.InListOrder(snapshot.TemporaryChats);
    }

    /// <summary>
    /// Shows what a search found: the list narrows to the hits, see <see cref="this.isShowingSearchResults"/>.
    /// </summary>
    /// <remarks>
    /// A search which begins scrolls the list to its top. The open chat learns whether the list shows it,
    /// see WorkspaceSearch.IsOpenChatListed.
    /// </remarks>
    /// <param name="snapshot">What the search found in the stored chats.</param>
    /// <param name="chatsInMemory">What the search found in the chats the list knows from memory, which takes the place of what it found in their stored state, see SearchChatsInMemoryAsync.</param>
    /// <param name="terms">The words of the search.</param>
    private void ShowSearchResults(WorkspaceSearchSnapshot snapshot, IReadOnlyList<(Guid ChatId, WorkspaceSearchResult? Result)> chatsInMemory, IReadOnlyList<string> terms)
    {
        this.isScrollToListTopPending |= !this.isShowingSearchResults;
        this.isShowingSearchResults = true;
        this.searchTerms = terms;

        this.nameMatchedWorkspaceIds.Clear();
        this.searchResultChatIds.Clear();
        this.chatPassages.Clear();
        foreach (var workspace in snapshot.Workspaces)
        {
            if (workspace.NameMatched)
                this.nameMatchedWorkspaceIds.Add(workspace.WorkspaceId);

            foreach (var result in workspace.Chats)
                this.AddSearchResult(result);
        }

        foreach (var result in snapshot.TemporaryChats)
            this.AddSearchResult(result);

        foreach (var (chatId, result) in chatsInMemory)
        {
            this.ForgetSearchResult(chatId);
            if (result is { } resultInMemory)
                this.AddSearchResult(resultInMemory);
        }

        this.PublishWhetherOpenChatIsListed();
    }

    /// <summary>
    /// Adds a chat which the search found, see <see cref="this.searchResultChatIds"/>.
    /// </summary>
    private void AddSearchResult(WorkspaceSearchResult result)
    {
        this.searchResultChatIds.Add(result.Chat.ChatId);
        if (result.Passages.Count > 0)
            this.chatPassages[result.Chat.ChatId] = result.Passages;
    }

    /// <summary>
    /// Takes back what the search found in a chat, such as in its stored state, which what it holds in
    /// memory replaces.
    /// </summary>
    private void ForgetSearchResult(Guid chatId)
    {
        this.searchResultChatIds.Remove(chatId);
        this.chatPassages.Remove(chatId);
    }

    /// <summary>
    /// Searches the chats the list knows from memory rather than from the disk, by the same rule as the
    /// stored ones: the chat each place keeps in memory, see ChatsInMemory, and the open chat, whose
    /// stored state may be older than what it holds now, or which was never saved.
    /// </summary>
    /// <param name="searchText">What the user typed.</param>
    /// <param name="includeThreadContents">Whether to search the content of the chats as well, not only their names.</param>
    /// <returns>For every such chat, what the search found in it, or null when it does not hold the words.</returns>
    private async Task<List<(Guid ChatId, WorkspaceSearchResult? Result)>> SearchChatsInMemoryAsync(string searchText, bool includeThreadContents)
    {
        var chats = new List<(WorkspaceTreeChat Row, ChatThread Thread)>();
        foreach (var place in this.workspaces.Select(workspace => workspace.WorkspaceId).Prepend(Guid.Empty))
            if (this.GetChatInMemory(place) is { } row && this.ChatsInMemory.Find(place) is { } thread)
                chats.Add((row, thread));

        if (this.CurrentChatThread is { } openChat && chats.All(chat => chat.Row.ChatId != openChat.ChatId) && this.FindRowOfOpenChat() is { } openRow)
            chats.Add((openRow with { Name = openChat.Name }, openChat));

        var results = new List<(Guid ChatId, WorkspaceSearchResult? Result)>();
        foreach (var (row, thread) in chats)
            results.Add((row.ChatId, await WorkspaceBehaviour.SearchChatInMemoryAsync(row, thread, searchText, includeThreadContents)));

        return results;
    }

    /// <summary>
    /// The row of the open chat in the list: the one which stands in for it while it was never saved, or
    /// its stored row. Null while the list does not show it, e.g., while its workspace's chats are not loaded.
    /// </summary>
    private WorkspaceTreeChat? FindRowOfOpenChat()
    {
        if (this.GetNeverSavedChat() is { } neverSavedChat)
            return neverSavedChat;

        foreach (var chat in this.workspaces.SelectMany(workspace => workspace.Chats).Concat(this.temporaryChats))
            if (this.IsCurrentChat(chat))
                return chat;

        return null;
    }

    /// <summary>
    /// Ends the narrowing of a search: the list shows all workspaces and chats again, the workspaces
    /// expanded and collapsed as before the search, and scrolls to the open chat.
    /// </summary>
    private void ClearSearchResults()
    {
        this.isScrollToCurrentChatPending |= this.isShowingSearchResults;
        this.isShowingSearchResults = false;
        this.searchTerms = [];
        this.nameMatchedWorkspaceIds.Clear();
        this.searchResultChatIds.Clear();
        this.chatPassages.Clear();
        this.searchExpandedWorkspaces.Clear();
        this.searchShowAllWorkspaceIds.Clear();
        this.isScrollToListTopPending = false;
        this.PublishWhetherOpenChatIsListed();
    }

    /// <summary>
    /// Whether the open chat is among the hits of the search.
    /// </summary>
    private bool IsOpenChatHit => this.CurrentChatThread is { } openChat && this.searchResultChatIds.Contains(openChat.ChatId);

    /// <summary>
    /// Whether the list shows the open chat, or the row which hides it: always without a search, and
    /// during one only while the open chat is a hit, or lies in a workspace which shows all of its chats,
    /// see <see cref="this.ShowsAllChatsInSearch"/>. Its workspace takes the mark of the open chat only then.
    /// </summary>
    private bool IsOpenChatListed => !this.isShowingSearchResults
                                     || this.IsOpenChatHit
                                     || this.workspaces.Any(workspace => workspace.WorkspaceId == this.CurrentChatThread?.WorkspaceId && this.ShowsAllChatsInSearch(workspace));

    /// <summary>
    /// Tells the open chat whether the list shows it, so that its title leads into the list only then.
    /// </summary>
    private void PublishWhetherOpenChatIsListed() => this.Search?.SetOpenChatListed(this.IsOpenChatListed);

    /// <summary>
    /// The workspaces the list shows: all of them, or during a search those which hold a hit, and those
    /// whose own names hold the words.
    /// </summary>
    private IReadOnlyList<WorkspaceTreeWorkspace> WorkspacesShown => this.isShowingSearchResults
        ? this.workspaces.Where(workspace => this.nameMatchedWorkspaceIds.Contains(workspace.WorkspaceId) || this.CountSearchResultsIn(workspace) > 0).ToList()
        : this.workspaces;

    /// <summary>
    /// Whether the section of the workspaces shows: while workspaces are used, and during a search only
    /// while it has something to show.
    /// </summary>
    private bool IsWorkspacesSectionShown => this.areWorkspacesShown && (!this.isShowingSearchResults || this.WorkspacesShown.Count > 0);

    /// <summary>
    /// The chats of a workspace which the list shows below it once it is expanded: all of them, or during a
    /// search only the hits, unless the workspace shows all of its chats, see <see cref="this.ShowsAllChatsInSearch"/>.
    /// </summary>
    /// <param name="workspace">The workspace.</param>
    /// <param name="neverSavedChat">The open chat which was never saved, see <see cref="this.GetNeverSavedChat"/>.</param>
    private IReadOnlyList<WorkspaceTreeChat> ChatsShownIn(WorkspaceTreeWorkspace workspace, WorkspaceTreeChat? neverSavedChat)
    {
        var chats = this.ChatsOfPlace(workspace.Chats, workspace.WorkspaceId, neverSavedChat);
        return this.isShowingSearchResults && !this.ShowsAllChatsInSearch(workspace) ? this.OnlyHits(chats) : chats;
    }

    /// <summary>
    /// Whether a workspace shows all of its chats during a search: once the user asked for them below its
    /// hits, see <see cref="this.GetShowAllChatsLabel"/>, and a workspace found only by its own name, which
    /// holds no hit and shows all of its chats rather than nothing, since the user may look for a chat in it.
    /// </summary>
    private bool ShowsAllChatsInSearch(WorkspaceTreeWorkspace workspace) => this.searchShowAllWorkspaceIds.Contains(workspace.WorkspaceId)
                                                                           || (this.nameMatchedWorkspaceIds.Contains(workspace.WorkspaceId) && this.CountSearchResultsIn(workspace) == 0);

    /// <summary>
    /// The line below the hits of an expanded workspace during a search, which shows the other chats of
    /// the workspace as well, or hides them again: "Show all chats" or "Show only hits". Null when the
    /// workspace needs none: without a search, without hits, or when every chat of it is a hit. It names no
    /// number: most chats of a workspace may be hits already, and a large number would promise more than
    /// the click adds.
    /// </summary>
    /// <remarks>
    /// So a user who searched for a workspace by its name sees all of its chats with one click, without
    /// losing the search. The hits keep their marks, and the other chats show in the secondary color, see
    /// <see cref="this.IsShownBesideTheHits"/>.
    /// </remarks>
    /// <param name="workspace">The workspace.</param>
    /// <param name="neverSavedChat">The open chat which was never saved, see <see cref="this.GetNeverSavedChat"/>.</param>
    private string? GetShowAllChatsLabel(WorkspaceTreeWorkspace workspace, WorkspaceTreeChat? neverSavedChat)
    {
        if (!this.isShowingSearchResults)
            return null;

        var chats = this.ChatsOfPlace(workspace.Chats, workspace.WorkspaceId, neverSavedChat);
        var hits = this.OnlyHits(chats).Count;
        if (hits == 0 || hits == chats.Count)
            return null;

        return this.searchShowAllWorkspaceIds.Contains(workspace.WorkspaceId) ? T("Show only hits") : T("Show all chats");
    }

    /// <summary>
    /// Shows all chats of a workspace during a search, or only its hits again.
    /// </summary>
    private void ToggleShowAllChatsInSearch(WorkspaceTreeWorkspace workspace)
    {
        if (!this.searchShowAllWorkspaceIds.Remove(workspace.WorkspaceId))
            this.searchShowAllWorkspaceIds.Add(workspace.WorkspaceId);

        // The open chat may be among the chats which show now, or hide again:
        this.PublishWhetherOpenChatIsListed();
    }

    /// <summary>
    /// Whether a chat shows during a search only since its workspace shows all of its chats, see
    /// <see cref="this.GetShowAllChatsLabel"/>: its name takes the secondary color, so that the hits still
    /// stand out. The open chat keeps the color of the text, since its row carries its own mark.
    /// </summary>
    private bool IsShownBesideTheHits(WorkspaceTreeChat chat) => this.isShowingSearchResults
                                                                 && this.searchShowAllWorkspaceIds.Contains(chat.WorkspaceId)
                                                                 && !this.searchResultChatIds.Contains(chat.ChatId)
                                                                 && !this.IsCurrentChat(chat);

    /// <summary>
    /// The chats outside of workspaces which the list shows: all of them, or during a search only the hits.
    /// </summary>
    /// <param name="neverSavedChat">The open chat which was never saved, see <see cref="this.GetNeverSavedChat"/>.</param>
    private IReadOnlyList<WorkspaceTreeChat> TemporaryChatsShown(WorkspaceTreeChat? neverSavedChat)
    {
        var chats = this.ChatsOfPlace(this.temporaryChats, Guid.Empty, neverSavedChat);
        return this.isShowingSearchResults ? this.OnlyHits(chats) : chats;
    }

    /// <summary>
    /// Whether the section of the chats outside of workspaces shows: always, and during a search only
    /// while it holds a hit.
    /// </summary>
    private bool IsTemporaryChatsSectionShown => !this.isShowingSearchResults || this.TemporaryChatsShown(this.GetNeverSavedChat()).Count > 0;

    private IReadOnlyList<WorkspaceTreeChat> OnlyHits(IReadOnlyList<WorkspaceTreeChat> chats) => chats.Where(chat => this.searchResultChatIds.Contains(chat.ChatId)).ToList();

    /// <summary>
    /// The words a text of the list marks: the words of the search, but only for a result.
    /// </summary>
    private IReadOnlyList<string> GetTermsToMark(bool isResult) => isResult && this.isShowingSearchResults ? this.searchTerms : [];

    /// <summary>
    /// How many of the results of the search lie in the chats of the given workspace, those from memory included.
    /// </summary>
    private int CountSearchResultsIn(WorkspaceTreeWorkspace workspace) => this.ChatsOfPlace(workspace.Chats, workspace.WorkspaceId, this.GetNeverSavedChat()).Count(chat => this.searchResultChatIds.Contains(chat.ChatId));

    /// <summary>
    /// Opens a chat the user clicked in the list.
    /// </summary>
    private async Task OpenChatAsync(WorkspaceTreeChat chat)
    {
        if (this.FindChatInMemory(chat) is { } chatInMemory)
        {
            await this.OpenChatInMemoryAsync(chatInMemory);
            return;
        }

        await this.LoadChatAsync(chat.ChatPath, true);
    }

    /// <summary>
    /// Opens a chat which lives in memory, see ChatsInMemory, just like a stored chat is opened.
    /// </summary>
    /// <remarks>
    /// The open chat may hold changes which would be lost, so the user is asked first, as
    /// LoadChatAsync does. The chat is opened as the very thread ChatsInMemory holds.
    /// </remarks>
    /// <param name="chatInMemory">The chat.</param>
    private async Task OpenChatInMemoryAsync(ChatThread chatInMemory)
    {
        if (!await this.MayLeaveOpenChatAsync())
            return;

        this.CurrentChatThread = chatInMemory;
        await this.CurrentChatThreadChanged.InvokeAsync(this.CurrentChatThread);
    }

    /// <summary>
    /// Asks the user whether to leave the open chat for another one, when its unsaved changes would be lost.
    /// </summary>
    /// <returns>True when the open chat may be left.</returns>
    private async Task<bool> MayLeaveOpenChatAsync()
    {
        if (!await MessageBus.INSTANCE.SendMessageUseFirstResult<bool, bool>(this, Event.HAS_CHAT_UNSAVED_CHANGES))
            return true;

        var dialogParameters = new DialogParameters<ConfirmDialog>
        {
            { x => x.Message, TA("Are you sure you want to load another chat? All unsaved changes will be lost.") },
        };

        var dialogReference = await this.DialogService.ShowAsync<ConfirmDialog>(T("Load Chat"), dialogParameters, DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        return dialogResult is { Canceled: false };
    }

    private bool IsWorkspacesSectionCollapsed => !this.isShowingSearchResults && this.SettingsManager.ConfigurationData.Workspace.IsWorkspacesSectionCollapsed;

    /// <summary>
    /// Whether the chats outside of workspaces are collapsed. While workspaces are switched off, the chats
    /// are alone in the list and never collapse; the stored choice stays for when workspaces come back.
    /// </summary>
    private bool IsTemporaryChatsSectionCollapsed => this.areWorkspacesShown && !this.isShowingSearchResults && this.SettingsManager.ConfigurationData.Workspace.IsTemporaryChatsSectionCollapsed;

    private static string GetSectionChevron(bool isCollapsed) => isCollapsed ? AppIcons.SECTION_COLLAPSED : AppIcons.SECTION_EXPANDED;

    /// <summary>
    /// The classes of a section's title, which sticks to the top of the list while it scrolls, also
    /// while it shows the results of a search. The second title sticks below the first one.
    /// </summary>
    private static string GetSectionHeaderClasses(bool isSecond) => isSecond
        ? "workspace-section-header is-sticky is-second px-2 pt-2"
        : "workspace-section-header is-sticky px-2 pt-2";

    /// <summary>
    /// Shows what the title of a section points to.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A section which holds the open chat out of sight marks its title, and a click on the title
    /// scrolls to that chat. Otherwise, a title which sticks to the top or the bottom of the list
    /// scrolls its section into its usual place. A title in its usual place, whose section shows its
    /// open chat or has none, does nothing: collapsing and expanding is the job of the button beside
    /// the title alone, so that a click on the title only ever moves the list.
    /// </para>
    /// <para>
    /// A collapsed section which holds the open chat opens to show it, as its marked title promises,
    /// and the list reveals the chat once the content of the section is drawn, see
    /// <see cref="this.OnAfterRenderAsync"/>.
    /// </para>
    /// </remarks>
    private async Task ClickSectionTitleAsync(ElementReference sectionStart, bool isCollapsed, bool containsCurrentChat, Func<Task> toggle)
    {
        if (!isCollapsed)
        {
            await this.TryRevealSectionAsync(sectionStart);
            return;
        }

        if (!containsCurrentChat)
            return;

        this.sectionToReveal = sectionStart;
        await toggle();
    }

    /// <summary>
    /// Scrolls the list to the open chat of a section, when it is in the section but out of sight,
    /// or else to the start of the section, when its title sticks to the top or the bottom of the list.
    /// </summary>
    /// <returns>True when the list scrolled, false when there was nothing to reveal.</returns>
    private async Task<bool> TryRevealSectionAsync(ElementReference sectionStart)
    {
        try
        {
            return await this.JsRuntime.InvokeAsync<bool>("revealSection", sectionStart);
        }
        catch (JSDisconnectedException)
        {
            // Nobody is left to see the list.
            return false;
        }
        catch (JSException ex)
        {
            this.Logger.LogWarning(ex, "Failed to reveal a section of the list.");
            return false;
        }
    }

    /// <summary>
    /// Shows the open chat or its place, once the user clicked that part of the path above the chat.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Whatever hides the part expands first: the section of the chat, and for the chat itself also its
    /// workspace. The place of a chat in a workspace is the row of its workspace. The place of a chat
    /// outside of workspaces is their section, and its click does what a click on the title of that
    /// section does, see <see cref="this.ClickSectionTitleAsync"/>.
    /// </para>
    /// <para>
    /// The list scrolls once it drew the part, see <see cref="this.OnAfterRenderAsync"/>, and only when
    /// the part is out of sight. A list which just came into being shows the part instead of merely
    /// scrolling to the open chat.
    /// </para>
    /// </remarks>
    /// <param name="part">The part the user clicked.</param>
    public async Task RevealAsync(BreadcrumbPart part)
    {
        if (this.CurrentChatThread is not { } openChat)
            return;

        var workspaceId = openChat.WorkspaceId;
        if (workspaceId == Guid.Empty)
        {
            if (part is BreadcrumbPart.CHAT && this.IsTemporaryChatsSectionCollapsed)
                await this.ToggleTemporaryChatsSectionAsync();
        }
        else
        {
            if (this.IsWorkspacesSectionCollapsed)
                await this.ToggleWorkspacesSectionAsync();

            if (part is BreadcrumbPart.CHAT && !this.IsWorkspaceExpanded(workspaceId))
            {
                if (this.isShowingSearchResults)
                    this.searchExpandedWorkspaces[workspaceId] = true;
                else
                {
                    this.expandedWorkspaceIds.Add(workspaceId);
                    await this.EnsureWorkspaceChatsLoadedAsync(workspaceId);
                }
            }
        }

        this.isScrollToCurrentChatPending = false;
        this.partToReveal = part;
        this.StateHasChanged();
    }

    /// <summary>
    /// Scrolls the list to a part of the path above the chat, once the list drew it, see
    /// <see cref="this.RevealAsync"/>.
    /// </summary>
    /// <param name="part">The part the user clicked.</param>
    private async Task RevealDrawnPartAsync(BreadcrumbPart part)
    {
        if (this.CurrentChatThread is not { } openChat)
            return;

        if (part is BreadcrumbPart.CHAT)
            await this.TryRevealRowAsync(".workspace-chat.is-current");

        else if (openChat.WorkspaceId != Guid.Empty)
            await this.TryRevealRowAsync($".{WORKSPACE_OF_CURRENT_CHAT_CLASS}");

        else
            await this.ClickSectionTitleAsync(this.temporaryChatsSectionStart, this.IsTemporaryChatsSectionCollapsed, this.IsCurrentChatAmongTemporaryChats, this.ToggleTemporaryChatsSectionAsync);
    }

    /// <summary>
    /// Scrolls the first row of the list which matches the selector into the middle of the list, when it
    /// is out of sight: beyond the list, or behind a title which sticks to its top or bottom.
    /// </summary>
    /// <param name="selector">The CSS selector of the row.</param>
    private async Task TryRevealRowAsync(string selector)
    {
        try
        {
            await this.JsRuntime.InvokeVoidAsync("revealRow", this.listElement, selector);
        }
        catch (JSDisconnectedException)
        {
            // Nobody is left to see the list.
        }
        catch (JSException ex)
        {
            this.Logger.LogWarning(ex, "Failed to reveal a row of the list.");
        }
    }

    private async Task ToggleWorkspacesSectionAsync()
    {
        this.SettingsManager.ConfigurationData.Workspace.IsWorkspacesSectionCollapsed = !this.SettingsManager.ConfigurationData.Workspace.IsWorkspacesSectionCollapsed;
        await this.SettingsManager.StoreSettings();
    }

    private async Task ToggleTemporaryChatsSectionAsync()
    {
        this.SettingsManager.ConfigurationData.Workspace.IsTemporaryChatsSectionCollapsed = !this.SettingsManager.ConfigurationData.Workspace.IsTemporaryChatsSectionCollapsed;
        await this.SettingsManager.StoreSettings();
    }

    /// <summary>
    /// Whether the chats of the given workspace are shown.
    /// </summary>
    /// <remarks>
    /// During a search, a workspace which holds hits shows them, while one found only by its own name
    /// stays collapsed and shows all of its chats once the user opens it; a collapsed one tells how many
    /// hits it holds. Whatever the user expands or collapses during the search counts from then on, until
    /// the search ends, and leaves the state of the whole list alone.
    /// </remarks>
    private bool IsWorkspaceExpanded(Guid workspaceId)
    {
        if (!this.isShowingSearchResults)
            return this.expandedWorkspaceIds.Contains(workspaceId);

        if (this.searchExpandedWorkspaces.TryGetValue(workspaceId, out var isExpanded))
            return isExpanded;

        return this.workspaces.Any(workspace => workspace.WorkspaceId == workspaceId && this.CountSearchResultsIn(workspace) > 0);
    }

    /// <summary>
    /// Expands or collapses a workspace, and loads its chats when they are missing.
    /// </summary>
    private async Task ToggleWorkspaceAsync(WorkspaceTreeWorkspace workspace)
    {
        // The results of a search hold the chats of their workspaces already:
        if (this.isShowingSearchResults)
        {
            this.searchExpandedWorkspaces[workspace.WorkspaceId] = !this.IsWorkspaceExpanded(workspace.WorkspaceId);
            return;
        }

        if (this.expandedWorkspaceIds.Remove(workspace.WorkspaceId))
            return;

        this.expandedWorkspaceIds.Add(workspace.WorkspaceId);
        await this.EnsureWorkspaceChatsLoadedAsync(workspace.WorkspaceId);
    }

    #region Highlighting the open chat

    //
    // The open chat is marked where the user can see it: on its own row, or else on the closest row
    // which hides it -- its collapsed workspace, or the collapsed section. Whatever carries the mark
    // gets the class "is-current", which is also what the list scrolls to.
    //

    private bool IsCurrentChat(WorkspaceTreeChat chat) => this.CurrentChatThread is { } openChat
                                                          && chat.ChatId == openChat.ChatId
                                                          && chat.WorkspaceId == openChat.WorkspaceId;

    private bool IsWorkspaceOfCurrentChat(Guid workspaceId) => workspaceId != Guid.Empty && this.CurrentChatThread?.WorkspaceId == workspaceId;

    private bool IsWorkspaceOfCurrentChatListed => this.workspaces.Any(workspace => this.IsWorkspaceOfCurrentChat(workspace.WorkspaceId));

    private bool IsCurrentChatAmongTemporaryChats => this.temporaryChats.Any(this.IsCurrentChat) || this.GetNeverSavedChat() is { IsTemporary: true } || this.IsCurrentChatListedInMemory;

    /// <summary>
    /// Whether the open chat is a chat which the list shows from memory, see GetChatInMemory.
    /// </summary>
    private bool IsCurrentChatListedInMemory => this.CurrentChatThread is { } openChat && this.GetChatInMemory(openChat.WorkspaceId) is { } row && row.ChatId == openChat.ChatId;

    /// <summary>
    /// The name a chat shows in the list. The open chat shows the name it has right now, which for its new chat follows the message being written.
    /// </summary>
    /// <param name="chat">The chat.</param>
    private string GetChatName(WorkspaceTreeChat chat)
    {
        var name = this.IsCurrentChat(chat) ? this.CurrentChatThread!.Name : chat.Name;
        if (!string.IsNullOrWhiteSpace(name))
            return name;

        return this.IsNewChat(chat) ? T("New chat") : T("Empty chat");
    }

    /// <summary>
    /// Whether a chat is the new chat of its place. For the open chat, the list asks the chat itself, which was sent maybe since it was stored last.
    /// </summary>
    /// <param name="chat">The chat.</param>
    private bool IsNewChat(WorkspaceTreeChat chat) => this.IsCurrentChat(chat) ? this.CurrentChatThread!.IsNewChat : chat.IsNewChat;

    /// <summary>
    /// Whether some row of the list carries the mark of the open chat.
    /// </summary>
    private bool IsCurrentChatMarked()
    {
        if (this.CurrentChatThread is not { } openChat || !this.IsOpenChatListed)
            return false;

        if (openChat.WorkspaceId == Guid.Empty)
            return this.IsCurrentChatAmongTemporaryChats;

        foreach (var workspace in this.workspaces)
        {
            if (workspace.WorkspaceId != openChat.WorkspaceId)
                continue;

            if (this.IsWorkspacesSectionCollapsed || !this.IsWorkspaceExpanded(workspace.WorkspaceId))
                return true;

            return workspace.ChatsLoaded && (workspace.Chats.Any(this.IsCurrentChat) || this.GetNeverSavedChat() is not null || this.IsCurrentChatListedInMemory);
        }

        return false;
    }

    /// <summary>
    /// The classes of a workspace's list item.
    /// </summary>
    /// <remarks>
    /// An expanded workspace of the open chat only takes the primary color, since the chat itself
    /// carries the mark. A collapsed one carries the mark in its place.
    /// </remarks>
    private string GetWorkspaceItemClasses(WorkspaceTreeWorkspace workspace, bool isExpanded)
    {
        var classes = CLICKABLE_ITEM_CLASSES;
        if (this.IsWorkspaceOfCurrentChat(workspace.WorkspaceId) && this.IsOpenChatListed)
            classes += isExpanded ? $" {WORKSPACE_OF_CURRENT_CHAT_CLASS} mud-primary-text" : $" {WORKSPACE_OF_CURRENT_CHAT_CLASS} {CURRENT_ITEM_CLASSES}";

        if (this.itemIdWithOpenMenu == workspace.WorkspaceId)
            classes += " is-menu-open";

        return classes;
    }

    /// <summary>
    /// The classes of a chat's list item.
    /// </summary>
    /// <remarks>
    /// A chat inside a workspace is indented by one icon: its own icon starts where the folder icon
    /// of its workspace ends, after the gutter of 16 pixels and the icon of 24.
    /// </remarks>
    private string GetChatItemClasses(WorkspaceTreeChat chat, bool isNested)
    {
        var classes = $"{CLICKABLE_ITEM_CLASSES} workspace-chat";
        if (isNested)
            classes += " pl-10";

        if (this.IsCurrentChat(chat))
            classes += $" {CURRENT_ITEM_CLASSES}";

        if (this.itemIdWithOpenMenu == chat.ChatId)
            classes += " is-menu-open";

        return classes;
    }

    /// <summary>
    /// What the icon of a chat shows: its state, or that its messages, attached files, or sources hold
    /// words of the search.
    /// </summary>
    private ChatIndicator GetChatIcon(WorkspaceTreeChat chat, ChatIndicator state) => this.chatPassages.ContainsKey(chat.ChatId) ? ChatIndicator.FOUND_IN_CHAT : state;

    #endregion

    #region Saving the open chat by hand

    //
    // While chats are saved by hand, the open chat shows whether it holds changes the user did not
    // save yet, with a dot after its name and a button to save it. A chat which was never saved
    // shows up as well, in the place it will be saved to: first among the chats of its workspace, or
    // first among the other chats. Saving it puts it there for real, so nothing moves. Leaving a chat
    // asks the user to save it or to give up the changes, except for the new chat of a place, which
    // the list keeps showing from memory until the user sends, saves, or deletes it, see ChatsInMemory.
    // A place which never stores its chats shows its one chat from memory as well, marked as not
    // stored, without a dot or a button to save it.
    //

    /// <summary>
    /// Whether the user saves the chats of the given place by hand.
    /// </summary>
    /// <param name="workspaceId">The workspace of the chats, or <see cref="Guid.Empty"/> for the chats outside of workspaces.</param>
    private bool IsSavedByHand(Guid workspaceId) => this.SettingsManager.ConfigurationData.Workspace.GetStorageBehavior(workspaceId) is WorkspaceStorageBehavior.STORE_CHATS_MANUALLY;

    /// <summary>
    /// Whether the given chat shows that it holds changes the user did not save yet.
    /// </summary>
    /// <param name="chat">The chat.</param>
    private bool HasUnsavedChanges(WorkspaceTreeChat chat)
    {
        if (!this.IsSavedByHand(chat.WorkspaceId))
            return false;

        if (this.FindChatInMemory(chat) is not null)
            return this.ChatsInMemory.HasUnsavedChanges(chat.ChatId);

        return this.IsCurrentChat(chat) && this.SaveState?.IsUnsaved(chat.ChatId) is true;
    }

    /// <summary>
    /// Whether the chats of the given place are never stored, so that the place has exactly one chat, which lives in memory.
    /// </summary>
    /// <param name="workspaceId">The workspace of the chats, or <see cref="Guid.Empty"/> for the chats outside of workspaces.</param>
    private bool IsNeverStored(Guid workspaceId) => this.SettingsManager.ConfigurationData.Workspace.GetStorageBehavior(workspaceId) is WorkspaceStorageBehavior.DISABLE_WORKSPACES;

    /// <summary>
    /// The chat a place keeps in memory, as the row which shows it, see ChatsInMemory: the new chat of
    /// the place, or the one chat of a place which never stores its chats.
    /// </summary>
    /// <param name="workspaceId">The workspace, or <see cref="Guid.Empty"/> for the chats outside of workspaces.</param>
    /// <returns>The row, or null when the place keeps no chat in memory.</returns>
    private WorkspaceTreeChat? GetChatInMemory(Guid workspaceId)
    {
        if (this.ChatsInMemory.Find(workspaceId) is not { } chatInMemory)
            return null;

        // Saved by hand before, it lies on the disk as well, from where it can be deleted:
        var chatPath = WorkspaceBehaviour.IsChatExisting(new(chatInMemory.WorkspaceId, chatInMemory.ChatId))
            ? WorkspaceBehaviour.GetChatDirectory(chatInMemory.WorkspaceId, chatInMemory.ChatId)
            : string.Empty;

        return new WorkspaceTreeChat(chatInMemory.WorkspaceId, chatInMemory.ChatId, chatPath, chatInMemory.Name, DateTimeOffset.Now, IsTemporary: workspaceId == Guid.Empty, IsNewChat: chatInMemory.IsNewChat);
    }

    /// <summary>
    /// The thread of a row which shows a chat from memory, or null for any other row.
    /// </summary>
    /// <param name="chat">The row.</param>
    private ChatThread? FindChatInMemory(WorkspaceTreeChat chat) => this.GetChatInMemory(chat.WorkspaceId) is { } row && row.ChatId == chat.ChatId
        ? this.ChatsInMemory.Find(chat.WorkspaceId)
        : null;

    /// <summary>
    /// What the mark of a chat which is never stored tells.
    /// </summary>
    private string NotStoredText => T("Not stored: this chat is deleted once AI Studio is closed or a new chat is started here");

    /// <summary>
    /// The open chat, while it holds messages but was never saved, as the row which stands in for it
    /// until it is saved. Null otherwise, and while the list does not know yet what is saved.
    /// </summary>
    /// <remarks>
    /// Not for a chat which lives in memory, which has a row of its own, see GetChatInMemory.
    /// </remarks>
    private WorkspaceTreeChat? GetNeverSavedChat()
    {
        if (this.CurrentChatThread is not { } openChat || openChat.IsNewChat || !openChat.Blocks.Any(block => !block.HideFromUser))
            return null;

        var chat = new WorkspaceTreeChat(openChat.WorkspaceId, openChat.ChatId, ChatPath: string.Empty, openChat.Name, DateTimeOffset.Now, IsTemporary: openChat.WorkspaceId == Guid.Empty);
        if (!this.HasUnsavedChanges(chat))
            return null;

        if (chat.IsTemporary)
            return this.temporaryChats.Any(this.IsCurrentChat) ? null : chat;

        foreach (var workspace in this.workspaces)
        {
            if (workspace.WorkspaceId != openChat.WorkspaceId)
                continue;

            return workspace.ChatsLoaded && !workspace.Chats.Any(this.IsCurrentChat) ? chat : null;
        }

        return null;
    }

    /// <summary>
    /// The chats of a place as the list shows them: the chat in memory first, then the stored new chat,
    /// then the open chat which was never saved, when they belong there, then the other chats.
    /// </summary>
    /// <param name="chats">The stored chats of the place, in their order, see WorkspaceTreeChat.InListOrder.</param>
    /// <param name="workspaceId">The workspace of the chats, or <see cref="Guid.Empty"/> for the chats outside of workspaces.</param>
    /// <param name="neverSavedChat">The open chat which was never saved, see <see cref="this.GetNeverSavedChat"/>.</param>
    private IReadOnlyList<WorkspaceTreeChat> ChatsOfPlace(IReadOnlyList<WorkspaceTreeChat> chats, Guid workspaceId, WorkspaceTreeChat? neverSavedChat)
    {
        var chatInMemory = this.GetChatInMemory(workspaceId);
        var isNeverSavedChatHere = neverSavedChat is { } neverSaved && neverSaved.WorkspaceId == workspaceId;
        if (chatInMemory is null && !isNeverSavedChatHere)
            return chats;

        // The row from memory takes the place of the stored state of the same chat, which may be older:
        var storedChats = chatInMemory is { } inMemory ? chats.Where(chat => chat.ChatId != inMemory.ChatId).ToList() : chats;
        var shownChats = new List<WorkspaceTreeChat>();
        if (chatInMemory is { } chatInMemoryRow)
            shownChats.Add(chatInMemoryRow);

        shownChats.AddRange(storedChats.Where(chat => chat.IsNewChat));
        if (isNeverSavedChatHere)
            shownChats.Add(neverSavedChat!.Value);

        shownChats.AddRange(storedChats.Where(chat => !chat.IsNewChat));
        return shownChats;
    }

    /// <summary>
    /// What the dot after the name of a chat tells, while it holds unsaved changes.
    /// </summary>
    /// <param name="isNeverSaved">Whether the chat was never saved.</param>
    private string GetUnsavedChangesText(bool isNeverSaved) => isNeverSaved ? T("This chat is not saved yet") : T("This chat has unsaved changes");

    /// <summary>
    /// Saves a chat from its row: the open chat just like the save button of its toolbar, and a chat
    /// from memory which is not open right where it is.
    /// </summary>
    /// <param name="chat">The row of the chat.</param>
    private async Task SaveChatAsync(WorkspaceTreeChat chat)
    {
        if (this.IsCurrentChat(chat))
        {
            await this.SaveChatRequested.InvokeAsync();
            return;
        }

        if (this.FindChatInMemory(chat) is not { } chatInMemory || this.IsChatBusy(chatInMemory.ChatId))
            return;

        if (!await WorkspaceBehaviour.StoreChatAsync(chatInMemory))
            return;

        this.ChatsInMemory.SetUnsavedChanges(chatInMemory.ChatId, false);
        await this.LoadTreeItemsAsync(startPrefetch: false);
    }

    /// <summary>
    /// Deletes a chat which lives in memory, after asking the user, see ChatsInMemory.
    /// </summary>
    /// <remarks>
    /// It may lie on the disk as well, when the user saved it by hand before. Like every chat, it
    /// stays while an answer is being written for it or a transcript is being made. The transcripts
    /// which only it knows go along, see ChatsInMemory.Discard.
    /// </remarks>
    /// <param name="chatInMemory">The chat.</param>
    private async Task DeleteChatInMemoryAsync(ChatThread chatInMemory)
    {
        if (this.IsChatBusy(chatInMemory.ChatId))
            return;

        if (!await WorkspaceBehaviour.AskToDeleteChatAsync(this.DialogService, chatInMemory))
            return;

        if (WorkspaceBehaviour.IsChatExisting(new(chatInMemory.WorkspaceId, chatInMemory.ChatId)) && !await WorkspaceBehaviour.DeleteChatWithoutAskingAsync(chatInMemory.WorkspaceId, chatInMemory.ChatId))
            return;

        this.ChatsInMemory.Discard(chatInMemory);
        this.MediaTranscriptionService.ClearOwnerState(ImportOwner.ForChat(chatInMemory.ChatId));
        await this.LoadTreeItemsAsync(startPrefetch: false);

        if (this.CurrentChatThread?.ChatId == chatInMemory.ChatId)
        {
            this.CurrentChatThread = null;
            await this.CurrentChatThreadChanged.InvokeAsync(this.CurrentChatThread);
        }
    }

    /// <summary>
    /// Makes the list show what the disk holds now, e.g., the name of a new chat which follows the message being written.
    /// </summary>
    public Task ShowStoredChatsAsync() => this.LoadTreeItemsAsync(startPrefetch: false);

    private void OnSaveStateChanged() => this.SafeStateHasChanged().Observe($"{nameof(Workspaces)}: showing whether the open chat is saved");

    #endregion

    /// <summary>
    /// Keeps the buttons of a row visible while its menu is open, which the pointer leaves for the menu.
    /// </summary>
    /// <param name="itemId">The ID of the chat or workspace whose menu opened or closed.</param>
    /// <param name="isOpen">Whether the menu is open now.</param>
    private void ItemMenuOpenChanged(Guid itemId, bool isOpen)
    {
        if (isOpen)
            this.itemIdWithOpenMenu = itemId;
        else if (this.itemIdWithOpenMenu == itemId)
            this.itemIdWithOpenMenu = Guid.Empty;
    }

    /// <summary>
    /// Whether an answer is being written for the given chat, or a transcript is being made for it.
    /// </summary>
    /// <param name="chatId">The chat to check.</param>
    private bool IsChatBusy(Guid chatId) => this.AIJobService.IsChatGenerationActive(chatId) || this.MediaTranscriptionService.IsBusy(ImportOwner.ForChat(chatId));

    /// <summary>
    /// The icon of a chat, which also tells what is going on in it: a transcript, an answer being
    /// written, or an answer which the user has not seen yet.
    /// </summary>
    private ChatIndicator GetChatIndicator(Guid chatId)
    {
        var answer = this.AIJobService.TryGetChatSnapshot(chatId);
        return ChatIndicator.Of(
            this.MediaTranscriptionService.GetSnapshot(ImportOwner.ForChat(chatId))?.Status,
            answer?.Status,
            answer?.IsOutcomeSeen ?? true);
    }

    /// <summary>
    /// The color of the folder of a collapsed workspace which shows a dot, or null when it needs none.
    /// </summary>
    /// <remarks>
    /// A collapsed workspace hides the icons of its chats, so its folder shows a dot when one of them
    /// waits for the user or holds an answer or a transcript the user has not seen yet, and takes the
    /// color of that chat's icon. The color takes the place of the primary color which marks the
    /// workspace of the open chat; its row keeps that mark. A chat which waits for the user to confirm a
    /// tool call comes first, since its answer stops until the user decides, then a failure, then an
    /// unread result. An expanded workspace shows the chats' icons themselves and needs no dot.
    /// </remarks>
    private Color? GetWorkspaceMarkColor(WorkspaceTreeWorkspace workspace, bool isExpanded)
    {
        if (isExpanded || !workspace.ChatsLoaded)
            return null;

        var indicators = workspace.Chats.Select(chat => this.GetChatIndicator(chat.ChatId)).ToHashSet();
        if (indicators.Contains(ChatIndicator.WAITING_FOR_CONFIRMATION))
            return ChatIndicator.WAITING_FOR_CONFIRMATION.Color;

        if (indicators.Contains(ChatIndicator.ANSWER_FAILED))
            return ChatIndicator.ANSWER_FAILED.Color;

        if (indicators.Contains(ChatIndicator.ANSWER_UNREAD))
            return ChatIndicator.ANSWER_UNREAD.Color;

        return null;
    }

    /// <summary>
    /// How much a chat's icon stands out.
    /// </summary>
    /// <remarks>
    /// The plain chat icon is in almost every row, so it stays in the background unless its chat is
    /// open. An icon telling a status stands out in full.
    /// </remarks>
    private string? GetChatIconStyle(WorkspaceTreeChat chat, ChatIndicator indicator) => indicator.IsStatus || this.IsCurrentChat(chat) ? null : "opacity: 0.6;";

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

    private void OnSearchTextChanged() => this.InvokeAsync(() => this.SearchAsync(isTyping: true)).Observe($"{nameof(Workspaces)}: searching the chats");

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

    /// <summary>
    /// Searches the chats for the text of the search, in two steps, and shows what it found.
    /// </summary>
    /// <remarks>
    /// The names come first, right away and with every key the user types, since they are in memory.
    /// The messages of the chats have to be read from the disk, so their search waits until the user
    /// paused typing and runs in the background, while the field shows a progress line; a key typed
    /// meanwhile cancels it. The list narrows to the hits, see <see cref="this.isShowingSearchResults"/>.
    /// An empty text brings the whole list back.
    /// </remarks>
    /// <param name="isTyping">Whether the user changed the text, rather than the list changing under
    /// the search. Only typing waits for a pause before the contents are searched.</param>
    private async Task SearchAsync(bool isTyping)
    {
        await this.CancelSearchAsync();
        if (this.Search is not { } search || !this.HasSearchQuery)
        {
            this.Search?.SetSearchingContents(false);
            this.ClearSearchResults();
            await this.SafeStateHasChanged();
            return;
        }

        var text = search.Text;
        var terms = SearchText.ParseTerms(text);
        this.hasSearchedContents = false;
        this.searchCancellationTokenSource = new CancellationTokenSource();
        var token = this.searchCancellationTokenSource.Token;
        var revision = ++this.searchRevision;
        bool IsOutdated() => this.isDisposed || token.IsCancellationRequested || revision != this.searchRevision;

        try
        {
            var nameMatches = await WorkspaceBehaviour.SearchWorkspaceChatsAsync(text, includeThreadContents: false, token);
            if (IsOutdated())
                return;

            //
            // The search loaded the chats of all workspaces, which the list may not show yet. A workspace
            // which opens to show what was found would otherwise wait for its chats:
            //
            await this.LoadTreeItemsAsync(startPrefetch: false, searchAgain: false);
            if (IsOutdated())
                return;

            //
            // The chats from memory are searched after the stored ones, so that what they hold now
            // takes the place of their stored state:
            //
            this.ShowSearchResults(nameMatches, await this.SearchChatsInMemoryAsync(text, includeThreadContents: false), terms);
            await this.SafeStateHasChanged();

            if (isTyping)
                await Task.Delay(CONTENT_SEARCH_DELAY, token);

            search.SetSearchingContents(true);
            var allMatches = await WorkspaceBehaviour.SearchWorkspaceChatsAsync(text, includeThreadContents: true, token);
            if (IsOutdated())
                return;

            this.ShowSearchResults(allMatches, await this.SearchChatsInMemoryAsync(text, includeThreadContents: true), terms);
            this.hasSearchedContents = true;
        }
        catch (OperationCanceledException)
        {
            // Expected when the user keeps typing or closes the search.
        }
        catch (Exception ex)
        {
            this.Logger.LogWarning(ex, "Failed while searching workspace chats.");
            if (!IsOutdated())
            {
                this.ShowSearchResults(new([], []), [], terms);
                this.hasSearchedContents = true;
            }
        }
        finally
        {
            //
            // A newer search tells the field about its own progress, and an empty text ended it:
            //
            if (revision == this.searchRevision)
            {
                search.SetSearchingContents(false);
                await this.SafeStateHasChanged();
            }
        }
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

    /// <summary>
    /// Reads the workspaces and their chats from the disk anew, e.g., after another program changed them.
    /// </summary>
    private async Task ForceRefreshFromDiskAsync()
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
    public async Task<ChatThread?> CopyChatAsync(ChatThread sourceChat, IContent? lastContent = null)
    {
        var copy = await WorkspaceBehaviour.CopyChatAsync(this.DialogService, sourceChat, lastContent);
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

        if (switchToChat && !await this.MayLeaveOpenChatAsync())
            return null;

        try
        {
            var chatData = await File.ReadAllTextAsync(Path.Join(chatPath, "thread.json"), Encoding.UTF8);
            var chat = JsonSerializer.Deserialize<ChatThread>(chatData, WorkspaceBehaviour.JSON_OPTIONS);
            if (chat is not null)
                chat = this.AIJobService.TryGetLiveChatThread(chat.ChatId) ?? chat;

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
        var chat = await this.LoadChatAsync(chatPath, false);
        
        // There is nothing left to delete, so the caller may go on:
        if (chat is null)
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

        // A new chat saved by hand lives in memory as well, see ChatsInMemory:
        this.ChatsInMemory.Forget(chat.ChatId);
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

        if (await WorkspaceBehaviour.AskForChatNameAsync(this.DialogService, chat.Name) is not { } chatName)
            return;

        chat.Name = chatName;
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

    /// <summary>
    /// Starts a new chat template from the chat of a tree item, as the menu beside the name of the open chat does.
    /// </summary>
    /// <remarks>
    /// The chat open right now goes as it is on the screen, as from the menu beside its name: only that
    /// state holds everything the chat read, so its template demands what the chat demands, see
    /// ChatTemplateDialog.AddFromChatAsync. Any other chat goes as it was stored. The chat stays open as
    /// it is, so nothing unsaved is at stake.
    /// </remarks>
    /// <param name="chatPath">The directory of the chat.</param>
    private async Task SaveChatAsTemplateFromTreeAsync(string? chatPath)
    {
        var chat = await this.LoadChatAsync(chatPath, false);
        if (chat is null)
            return;

        if (this.AIJobService.IsChatGenerationActive(chat.ChatId))
            return;

        if (this.CurrentChatThread is { } openChat && openChat.ChatId == chat.ChatId)
            chat = openChat;

        // A chat without a message of its own leaves nothing to start from, as in the menu beside its name:
        if (!chat.Blocks.Any(block => !block.HideFromUser))
            return;

        await ChatTemplateDialog.AddFromChatAsync(this.DialogService, this.SettingsManager, chat);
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
            { x => x.Counter, WorkspaceBehaviour.MAX_WORKSPACE_NAME_LENGTH },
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
            { x => x.Counter, WorkspaceBehaviour.MAX_WORKSPACE_NAME_LENGTH },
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

        // Counted as the user knows them, together with the open chat and the new chat which may not be stored yet:
        var chatCount = chatIds.Count;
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

        // So did its new chat, also when it lived in memory only:
        this.ChatsInMemory.ForgetPlace(workspaceId);
        await this.LoadTreeItemsAsync(startPrefetch: false);

        // The open chat went along with its workspace. Left on the screen, it would be stored again sooner or later:
        if (this.CurrentChatThread?.WorkspaceId == workspaceId)
        {
            this.CurrentChatThread = null;
            await this.CurrentChatThreadChanged.InvokeAsync(this.CurrentChatThread);
        }
    }

    /// <summary>
    /// Reads the chats of the given workspace, together with those which are not stored there.
    /// </summary>
    /// <remarks>
    /// The open chat may not be stored yet, while chats are saved by hand, and neither may the new
    /// chat of the workspace, which may already wait for a transcript, see ChatsInMemory. The open
    /// chat counts only once it is more than an empty new chat.
    /// </remarks>
    /// <param name="workspaceId">The workspace to read.</param>
    private HashSet<Guid> ReadChatIdsOfWorkspace(Guid workspaceId)
    {
        var chatIds = WorkspaceBehaviour.ReadChatIdsOfWorkspace(workspaceId).ToHashSet();
        if (this.CurrentChatThread is { IsNewChat: false } openChat && openChat.WorkspaceId == workspaceId)
            chatIds.Add(openChat.ChatId);

        if (this.ChatsInMemory.Find(workspaceId) is { } newChat)
            chatIds.Add(newChat.ChatId);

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
    /// What the user did not save reaches the new place only while that place stores chats
    /// automatically, see WorkspaceBehaviour.MoveChatAsync.
    /// </remarks>
    public async Task MoveChatAsync(ChatThread chat, Guid targetWorkspaceId)
    {
        await WorkspaceBehaviour.MoveChatAsync(chat, targetWorkspaceId, this.SettingsManager.ConfigurationData.Workspace.IsStoredAutomatically(targetWorkspaceId));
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

            //
            // The user changed the settings, perhaps the workspaces or the storing of chats. When
            // workspaces were switched on or off, the list builds itself anew from what it read already,
            // and a running search runs anew over what the list holds now. Otherwise, the buttons for a
            // new chat in a workspace may have to show or hide:
            //
            case Event.CONFIGURATION_CHANGED:
                if (this.areWorkspacesShown != this.SettingsManager.ConfigurationData.Workspace.UsesWorkspaces)
                    await this.LoadTreeItemsAsync(startPrefetch: false);
                else
                    await this.SafeStateHasChanged();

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
        if (this.Search is not null)
        {
            this.Search.TextChanged -= this.OnSearchTextChanged;

            // Without the list, nothing narrows it, so the title of the chat leads into it again:
            this.Search.SetOpenChatListed(true);
        }

        if (this.SaveState is not null)
            this.SaveState.Changed -= this.OnSaveStateChanged;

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
