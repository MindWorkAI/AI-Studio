using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

using AIStudio.Chat;
using AIStudio.Dialogs;
using AIStudio.Settings;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools;

public static partial class WorkspaceBehaviour
{
    public readonly record struct TryCreateWorkspaceResult(bool Success, WorkspaceTreeWorkspace Workspace);

    private sealed class WorkspaceChatCacheEntry
    {
        public Guid WorkspaceId { get; init; }

        public Guid ChatId { get; init; }

        public string ChatPath { get; init; } = string.Empty;

        public string ChatName { get; set; } = string.Empty;

        public DateTimeOffset LastEditTime { get; set; }

        public bool IsTemporary { get; init; }

        public bool IsNewChat { get; init; }
    }

    private sealed class WorkspaceCacheEntry
    {
        public Guid WorkspaceId { get; init; }

        public string WorkspacePath { get; init; } = string.Empty;

        public string WorkspaceName { get; set; } = string.Empty;

        public bool ChatsLoaded { get; set; }

        public List<WorkspaceChatCacheEntry> Chats { get; set; } = [];
    }

    private sealed class WorkspaceTreeCacheState
    {
        public Dictionary<Guid, WorkspaceCacheEntry> Workspaces { get; } = [];

        public List<Guid> WorkspaceOrder { get; } = [];

        public List<WorkspaceChatCacheEntry> TemporaryChats { get; set; } = [];

        public bool IsShellLoaded { get; set; }
    }

    private static readonly ILogger LOG = Program.LOGGER_FACTORY.CreateLogger(nameof(WorkspaceBehaviour));
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> CHAT_STORAGE_SEMAPHORES = new();
    private static readonly SemaphoreSlim WORKSPACE_TREE_CACHE_SEMAPHORE = new(1, 1);
    private static readonly WorkspaceTreeCacheState WORKSPACE_TREE_CACHE = new();

    private static readonly TimeSpan SEMAPHORE_TIMEOUT = TimeSpan.FromSeconds(6);
    private static volatile bool WORKSPACE_TREE_CACHE_INVALIDATED = true;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(WorkspaceBehaviour).Namespace, nameof(WorkspaceBehaviour));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(WorkspaceBehaviour).Namespace, nameof(WorkspaceBehaviour));

    public static readonly JsonSerializerOptions JSON_OPTIONS = new JsonSerializerOptions
    {
        WriteIndented = true,
        AllowTrailingCommas = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DictionaryKeyPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters =
        {
            new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper),
        },
        TypeInfoResolver = ChatJsonContext.Default,
    }.AsReadOnly();

    private static readonly TimeSpan PREFETCH_DELAY_DURATION = TimeSpan.FromMilliseconds(45);

    private static readonly string WORKSPACE_ROOT_DIRECTORY = Path.Join(SettingsManager.DataDirectory, "workspaces");

    private static readonly string TEMPORARY_CHATS_ROOT_DIRECTORY = Path.Join(SettingsManager.DataDirectory, "tempChats");

    /// <summary>
    /// Only for tests: the data directory which the roots of the workspaces and of the temporary chats are taken from.
    /// </summary>
    /// <remarks>
    /// The app sets its data directory once at startup, and both roots stay fixed from then on. The
    /// tests give every test a data directory of its own, though, while the fixed roots keep the one
    /// of whichever test touched this class first. Null, the default and the only value the app ever
    /// sees, keeps the fixed roots.
    /// </remarks>
    internal static string? TestDataDirectory { get; set; }

    private static string WorkspaceRootDirectory => TestDataDirectory is null ? WORKSPACE_ROOT_DIRECTORY : Path.Join(TestDataDirectory, "workspaces");

    private static string TemporaryChatsRootDirectory => TestDataDirectory is null ? TEMPORARY_CHATS_ROOT_DIRECTORY : Path.Join(TestDataDirectory, "tempChats");

    private static string ChatSemaphoreKey(Guid workspaceId, Guid chatId) => $"{workspaceId}_{chatId}";

    private static SemaphoreSlim GetChatSemaphore(Guid workspaceId, Guid chatId) =>
        CHAT_STORAGE_SEMAPHORES.GetOrAdd(ChatSemaphoreKey(workspaceId, chatId), _ => new SemaphoreSlim(1, 1));

    /// <summary>
    /// Drops the storage semaphore of a chat which does not exist anymore.
    /// </summary>
    /// <remarks>
    /// Deleting the chat is the one moment where we know that nobody will ask for this semaphore
    /// again; without this, the dictionary would keep one entry per chat the app ever touched. We
    /// do not dispose the semaphore, though: another operation might still be waiting on it, and
    /// disposing it under their feet would turn a deleted chat into an exception somewhere else.
    /// The garbage collector takes care of it once the last waiter is gone.
    /// </remarks>
    private static void ForgetChatSemaphore(Guid workspaceId, Guid chatId) =>
        CHAT_STORAGE_SEMAPHORES.TryRemove(ChatSemaphoreKey(workspaceId, chatId), out _);

    private static async Task<(bool Acquired, SemaphoreSlim Semaphore)> TryAcquireChatSemaphoreAsync(Guid workspaceId, Guid chatId, string callerName)
    {
        var semaphore = GetChatSemaphore(workspaceId, chatId);
        var acquired = await semaphore.WaitAsync(SEMAPHORE_TIMEOUT);

        if (!acquired)
            LOG.LogWarning("Failed to acquire chat storage semaphore within {Timeout} seconds for workspace '{WorkspaceId}', chat '{ChatId}' in method '{CallerName}'. Skipping operation to prevent potential race conditions or deadlocks.",
                SEMAPHORE_TIMEOUT.TotalSeconds,
                workspaceId,
                chatId,
                callerName);

        return (acquired, semaphore);
    }

    /// <summary>
    /// The file which marks a stored chat as the new chat of its place, see ChatThread.IsNewChat.
    /// </summary>
    /// <remarks>
    /// The list reads it next to the file with the name, so it knows the new chat of every place
    /// without reading a single thread. Storing the chat writes both from the thread.
    /// </remarks>
    private const string NEW_CHAT_MARKER_FILE = "newChat";

    /// <summary>
    /// How much of a message before a word of the search its passage shows at most, see SearchText.FindPassage.
    /// </summary>
    /// <remarks>
    /// The tooltip of a chat in the list shows one passage for each word, so each stays short: about a
    /// line and a half of the tooltip, enough to see the word in its place.
    /// </remarks>
    private const int PASSAGE_CHARACTERS_BEFORE = 20;

    /// <summary>
    /// How long the passage of a message gets at most, apart from its ellipses, see <see cref="PASSAGE_CHARACTERS_BEFORE"/>.
    /// </summary>
    private const int PASSAGE_MAXIMUM_LENGTH = 60;

    private static WorkspaceTreeChat ToPublicChat(WorkspaceChatCacheEntry chat) => new(chat.WorkspaceId, chat.ChatId, chat.ChatPath, chat.ChatName, chat.LastEditTime, chat.IsTemporary, chat.IsNewChat);

    /// <summary>
    /// Whether the chat in the given directory is the new chat of its place.
    /// </summary>
    /// <param name="chatDirectory">The directory of the chat.</param>
    private static bool IsMarkedAsNewChat(string chatDirectory) => File.Exists(Path.Join(chatDirectory, NEW_CHAT_MARKER_FILE));

    private static WorkspaceTreeWorkspace ToPublicWorkspace(WorkspaceCacheEntry workspace) => new(workspace.WorkspaceId,
        workspace.WorkspacePath,
        workspace.WorkspaceName,
        workspace.ChatsLoaded,
        workspace.Chats.Select(ToPublicChat).ToList());

    private static async Task<string> ReadNameOrDefaultAsync(string nameFilePath, string fallbackName)
    {
        try
        {
            if (!File.Exists(nameFilePath))
                return fallbackName;

            var name = await File.ReadAllTextAsync(nameFilePath, Encoding.UTF8);
            return string.IsNullOrWhiteSpace(name) ? fallbackName : name;
        }
        catch
        {
            return fallbackName;
        }
    }

    private static async Task<List<WorkspaceChatCacheEntry>> ReadWorkspaceChatsCoreAsync(Guid workspaceId, string workspacePath)
    {
        var chats = new List<WorkspaceChatCacheEntry>();
        if (!Directory.Exists(workspacePath))
            return chats;

        foreach (var chatPath in Directory.EnumerateDirectories(workspacePath))
        {
            if (!Guid.TryParse(Path.GetFileName(chatPath), out var chatId))
                continue;

            var chatName = await ReadNameOrDefaultAsync(Path.Join(chatPath, "name"), TB("Unnamed chat"));
            var chatThreadPath = Path.Join(chatPath, "thread.json");
            var lastEditTime = File.Exists(chatThreadPath) ? File.GetLastWriteTimeUtc(chatThreadPath) : DateTimeOffset.MinValue;
            chats.Add(new WorkspaceChatCacheEntry
            {
                WorkspaceId = workspaceId,
                ChatId = chatId,
                ChatPath = chatPath,
                ChatName = chatName,
                LastEditTime = lastEditTime,
                IsTemporary = false,
                IsNewChat = IsMarkedAsNewChat(chatPath),
            });
        }

        return chats.OrderByDescending(x => x.LastEditTime).ToList();
    }

    private static async Task<List<WorkspaceChatCacheEntry>> ReadTemporaryChatsCoreAsync()
    {
        var chats = new List<WorkspaceChatCacheEntry>();
        Directory.CreateDirectory(TemporaryChatsRootDirectory);

        foreach (var tempChatPath in Directory.EnumerateDirectories(TemporaryChatsRootDirectory))
        {
            if (!Guid.TryParse(Path.GetFileName(tempChatPath), out var chatId))
                continue;

            var chatName = await ReadNameOrDefaultAsync(Path.Join(tempChatPath, "name"), TB("Unnamed chat"));
            var chatThreadPath = Path.Join(tempChatPath, "thread.json");
            var lastEditTime = File.Exists(chatThreadPath) ? File.GetLastWriteTimeUtc(chatThreadPath) : DateTimeOffset.MinValue;
            chats.Add(new WorkspaceChatCacheEntry
            {
                WorkspaceId = Guid.Empty,
                ChatId = chatId,
                ChatPath = tempChatPath,
                ChatName = chatName,
                LastEditTime = lastEditTime,
                IsTemporary = true,
                IsNewChat = IsMarkedAsNewChat(tempChatPath),
            });
        }

        return chats.OrderByDescending(x => x.LastEditTime).ToList();
    }

    private static async Task EnsureTreeShellLoadedCoreAsync()
    {
        if (!WORKSPACE_TREE_CACHE_INVALIDATED && WORKSPACE_TREE_CACHE.IsShellLoaded)
            return;

        WORKSPACE_TREE_CACHE.Workspaces.Clear();
        WORKSPACE_TREE_CACHE.WorkspaceOrder.Clear();

        Directory.CreateDirectory(WorkspaceRootDirectory);
        foreach (var workspacePath in Directory.EnumerateDirectories(WorkspaceRootDirectory))
        {
            if (!Guid.TryParse(Path.GetFileName(workspacePath), out var workspaceId))
                continue;

            var workspaceName = await ReadNameOrDefaultAsync(Path.Join(workspacePath, "name"), TB("Unnamed workspace"));
            WORKSPACE_TREE_CACHE.Workspaces[workspaceId] = new WorkspaceCacheEntry
            {
                WorkspaceId = workspaceId,
                WorkspacePath = workspacePath,
                WorkspaceName = workspaceName,
                ChatsLoaded = false,
                Chats = [],
            };
            
            WORKSPACE_TREE_CACHE.WorkspaceOrder.Add(workspaceId);
        }

        WORKSPACE_TREE_CACHE.TemporaryChats = await ReadTemporaryChatsCoreAsync();
        WORKSPACE_TREE_CACHE.IsShellLoaded = true;
        WORKSPACE_TREE_CACHE_INVALIDATED = false;
    }

    private static void UpsertChatInCache(List<WorkspaceChatCacheEntry> chats, WorkspaceChatCacheEntry chat)
    {
        var existingIndex = chats.FindIndex(existing => existing.ChatId == chat.ChatId);
        if (existingIndex >= 0)
            chats[existingIndex] = chat;
        else
            chats.Add(chat);

        chats.Sort((a, b) => b.LastEditTime.CompareTo(a.LastEditTime));
    }

    private static void DeleteChatFromCache(List<WorkspaceChatCacheEntry> chats, Guid chatId)
    {
        var existingIndex = chats.FindIndex(existing => existing.ChatId == chatId);
        if (existingIndex >= 0)
            chats.RemoveAt(existingIndex);
    }

    /// <summary>
    /// Looks for the given words in what the user sees of a thread: the text of its messages and of the
    /// message not sent yet, the names of the files attached to them, and the titles and addresses of
    /// their sources.
    /// </summary>
    /// <remarks>
    /// The message not sent yet counts as one of the messages, the last one, as the chat shows it below
    /// the others: a new chat holds nothing else, and its name is just the beginning of that message.
    /// The words may be spread over all of these, so every word gets a passage of its own, which shows
    /// that the chat holds all of them: a passage around one word could show only that one, and other
    /// words of the search inside words of its own, such as "is" in "this". A passage prefers the text
    /// of a message, which tells the most, over the name of a file and the title of a source; of each
    /// kind it comes from the first place, in the order the chat shows its messages.
    /// </remarks>
    /// <param name="thread">The thread to search.</param>
    /// <param name="terms">The words to look for.</param>
    /// <param name="requiredTerms">The words the thread has to hold, such as those the name of the chat lacks; none for a chat found by its name.</param>
    /// <returns>Where the thread holds each word it holds, in the order of the words, when it holds the required ones; otherwise null.</returns>
    private static IReadOnlyList<ChatSearchPassage>? FindTermsInThread(ChatThread thread, IReadOnlyList<string> terms, IReadOnlyCollection<string> requiredTerms)
    {
        var messagePassages = new Dictionary<string, ChatSearchPassage>(StringComparer.OrdinalIgnoreCase);
        var filePassages = new Dictionary<string, ChatSearchPassage>(StringComparer.OrdinalIgnoreCase);
        var sourcePassages = new Dictionary<string, ChatSearchPassage>(StringComparer.OrdinalIgnoreCase);

        foreach (var block in thread.Blocks.OrderBy(block => block.Time))
        {
            if (block.HideFromUser || block.Content is not { } content)
                continue;

            if (content is ContentText { Text: { } text } && !string.IsNullOrWhiteSpace(text))
                FindTerms(text, messagePassages, term => new(ChatSearchPassageKind.MESSAGE, SearchText.FindPassage(text, [term], PASSAGE_CHARACTERS_BEFORE, PASSAGE_MAXIMUM_LENGTH), term));

            foreach (var file in content.FileAttachments ?? [])
                FindTerms(file.FileName, filePassages, term => new(ChatSearchPassageKind.ATTACHED_FILE, file.FileName, term));

            foreach (var source in content.Sources ?? [])
            {
                var titleAndAddress = string.IsNullOrWhiteSpace(source.Title) ? source.URL : $"{source.Title} ({source.URL})";
                FindTerms(titleAndAddress, sourcePassages, term => new(ChatSearchPassageKind.SOURCE, titleAndAddress, term));
            }
        }

        // The message the user has not sent yet, the last one, which shows below the others, in the composer:
        var unsentText = thread.Draft.Text;
        if (!string.IsNullOrWhiteSpace(unsentText))
            FindTerms(unsentText, messagePassages, term => new(ChatSearchPassageKind.MESSAGE, SearchText.FindPassage(unsentText, [term], PASSAGE_CHARACTERS_BEFORE, PASSAGE_MAXIMUM_LENGTH), term));

        foreach (var file in thread.Draft.FileAttachments)
            FindTerms(file.FileName, filePassages, term => new(ChatSearchPassageKind.ATTACHED_FILE, file.FileName, term));

        var passages = new List<ChatSearchPassage>();
        foreach (var term in terms)
            if (messagePassages.TryGetValue(term, out var passage) || filePassages.TryGetValue(term, out passage) || sourcePassages.TryGetValue(term, out passage))
                passages.Add(passage);

        var isFound = requiredTerms.All(required => passages.Any(passage => string.Equals(passage.Term, required, StringComparison.OrdinalIgnoreCase)));
        return isFound ? passages : null;

        // Notes the first place of each kind for every word the given place holds:
        void FindTerms(string place, Dictionary<string, ChatSearchPassage> passagesOfKind, Func<string, ChatSearchPassage> passageOf)
        {
            foreach (var term in terms)
                if (!passagesOfKind.ContainsKey(term) && place.Contains(term, StringComparison.OrdinalIgnoreCase))
                    passagesOfKind[term] = passageOf(term);
        }
    }

    private static bool WorkspaceNameExistsCore(string workspaceName, Guid excludedWorkspaceId = default)
    {
        return WORKSPACE_TREE_CACHE.Workspaces.Values.Any(workspace =>
            workspace.WorkspaceId != excludedWorkspaceId &&
            string.Equals(workspace.WorkspaceName.Trim(), workspaceName, StringComparison.OrdinalIgnoreCase));
    }

    /// <inheritdoc cref="FindTermsInThread"/>
    private static async Task<IReadOnlyList<ChatSearchPassage>?> FindTermsInThreadAsync(WorkspaceTreeChat chat, IReadOnlyList<string> terms, IReadOnlyCollection<string> requiredTerms, CancellationToken token)
    {
        var (acquired, semaphore) = await TryAcquireChatSemaphoreAsync(chat.WorkspaceId, chat.ChatId, nameof(FindTermsInThreadAsync));
        if (!acquired)
            return null;

        try
        {
            var threadPath = Path.Join(chat.ChatPath, "thread.json");
            if (!File.Exists(threadPath))
                return null;

            var chatData = await File.ReadAllTextAsync(threadPath, Encoding.UTF8, token);
            token.ThrowIfCancellationRequested();
            var thread = JsonSerializer.Deserialize<ChatThread>(chatData, JSON_OPTIONS);
            return thread is null ? null : FindTermsInThread(thread, terms, requiredTerms);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            LOG.LogWarning(ex, "Failed to search chat thread for workspace '{WorkspaceId}', chat '{ChatId}'.", chat.WorkspaceId, chat.ChatId);
            return null;
        }
        finally
        {
            semaphore.Release();
        }
    }

    /// <summary>
    /// Finds the chats which hold the given words, in their own names or, when asked for, inside: in their
    /// messages, sent or not, the names of their attached files, and their sources.
    /// </summary>
    /// <remarks>
    /// When the insides are searched, a chat found by its name gets passages too, as soon as it holds
    /// any of the words inside: the user sees that the words are in it as well.
    /// </remarks>
    /// <param name="chats">The chats to search.</param>
    /// <param name="terms">The words to find.</param>
    /// <param name="includeThreadContents">Whether to search the insides, which have to be read from the disk.</param>
    /// <param name="token">Cancels the search.</param>
    private static async Task<List<WorkspaceSearchResult>> SearchChatsAsync(IReadOnlyList<WorkspaceTreeChat> chats, IReadOnlyList<string> terms, bool includeThreadContents, CancellationToken token)
    {
        var results = new List<WorkspaceSearchResult>();
        foreach (var chat in chats)
        {
            token.ThrowIfCancellationRequested();
            if (await SearchChatAsync(chat, terms, includeThreadContents, requiredTerms => FindTermsInThreadAsync(chat, terms, requiredTerms, token)) is { } result)
                results.Add(result);
        }

        return results;
    }

    /// <summary>
    /// Finds the given words in a chat the list knows from memory rather than from the disk: one which
    /// lives in memory only, see ChatsInMemory, or the open chat, whose stored state may be older than
    /// what it holds now. The same rule holds as for the stored chats, see <see cref="SearchWorkspaceChatsAsync"/>.
    /// </summary>
    /// <param name="chat">The row of the chat in the list, whose name counts.</param>
    /// <param name="thread">What the chat holds now.</param>
    /// <param name="searchText">What the user typed.</param>
    /// <param name="includeThreadContents">Whether to search the content of the chat as well, not only its name.</param>
    /// <returns>The result, or null when the chat does not hold the words.</returns>
    public static Task<WorkspaceSearchResult?> SearchChatInMemoryAsync(WorkspaceTreeChat chat, ChatThread thread, string searchText, bool includeThreadContents)
    {
        var terms = SearchText.ParseTerms(searchText);
        return terms.Count == 0
            ? Task.FromResult<WorkspaceSearchResult?>(null)
            : SearchChatAsync(chat, terms, includeThreadContents, requiredTerms => Task.FromResult(FindTermsInThread(thread, terms, requiredTerms)));
    }

    /// <summary>
    /// Finds the words in one chat: in its own name, and, when asked for, in its content, see
    /// <see cref="SearchChatsAsync"/>.
    /// </summary>
    /// <param name="chat">The chat, whose name counts.</param>
    /// <param name="terms">The words to find.</param>
    /// <param name="includeThreadContents">Whether to search the content as well.</param>
    /// <param name="findInContent">Finds the words of the search in the content of the chat, from wherever the chat is kept, as long as the content holds the given required words.</param>
    private static async Task<WorkspaceSearchResult?> SearchChatAsync(WorkspaceTreeChat chat, IReadOnlyList<string> terms, bool includeThreadContents, Func<IReadOnlyCollection<string>, Task<IReadOnlyList<ChatSearchPassage>?>> findInContent)
    {
        var missingTerms = SearchText.MissingTerms(chat.Name, terms);
        if (missingTerms.Count == 0)
            return new WorkspaceSearchResult(chat, NameMatched: true, includeThreadContents ? WithNameLines(await findInContent([]) ?? []) : []);

        if (!includeThreadContents)
            return null;

        return await findInContent(missingTerms) is { } passages ? new WorkspaceSearchResult(chat, NameMatched: false, WithNameLines(passages)) : null;

        //
        // Once the content holds a word, every word gets a passage, in the order of the search: a word
        // which only the name holds shows the name, as it does for a chat whose name holds all words.
        //
        IReadOnlyList<ChatSearchPassage> WithNameLines(IReadOnlyList<ChatSearchPassage> contentPassages)
        {
            if (contentPassages.Count == 0)
                return contentPassages;

            var passages = new List<ChatSearchPassage>();
            foreach (var term in terms)
            {
                var contentPassage = contentPassages.Where(passage => string.Equals(passage.Term, term, StringComparison.OrdinalIgnoreCase)).Cast<ChatSearchPassage?>().FirstOrDefault();
                if (contentPassage is { } found)
                    passages.Add(found);
                else if (chat.Name.Contains(term, StringComparison.OrdinalIgnoreCase))
                    passages.Add(new(ChatSearchPassageKind.NAME, chat.Name, term));
            }

            return passages;
        }
    }

    private static async Task UpdateCacheAfterChatStored(Guid workspaceId, Guid chatId, string chatDirectory, string chatName, DateTimeOffset lastEditTime, bool isNewChat)
    {
        await WORKSPACE_TREE_CACHE_SEMAPHORE.WaitAsync();
        try
        {
            if (!WORKSPACE_TREE_CACHE.IsShellLoaded || WORKSPACE_TREE_CACHE_INVALIDATED)
                return;

            UpdateCacheAfterChatStoredCore(workspaceId, chatId, chatDirectory, chatName, lastEditTime, isNewChat);
        }
        finally
        {
            WORKSPACE_TREE_CACHE_SEMAPHORE.Release();
        }
    }

    /// <summary>Puts a stored chat into the cache. The caller holds the cache semaphore.</summary>
    private static void UpdateCacheAfterChatStoredCore(Guid workspaceId, Guid chatId, string chatDirectory, string chatName, DateTimeOffset lastEditTime, bool isNewChat)
    {
        var chatCacheEntry = new WorkspaceChatCacheEntry
        {
            WorkspaceId = workspaceId,
            ChatId = chatId,
            ChatPath = chatDirectory,
            ChatName = string.IsNullOrWhiteSpace(chatName) ? TB("Unnamed chat") : chatName,
            LastEditTime = lastEditTime,
            IsTemporary = workspaceId == Guid.Empty,
            IsNewChat = isNewChat,
        };

        if (workspaceId == Guid.Empty)
        {
            UpsertChatInCache(WORKSPACE_TREE_CACHE.TemporaryChats, chatCacheEntry);
            return;
        }

        if (WORKSPACE_TREE_CACHE.Workspaces.TryGetValue(workspaceId, out var workspace) && workspace.ChatsLoaded)
            UpsertChatInCache(workspace.Chats, chatCacheEntry);
    }

    private static async Task UpdateCacheAfterChatDeleted(Guid workspaceId, Guid chatId)
    {
        await WORKSPACE_TREE_CACHE_SEMAPHORE.WaitAsync();
        try
        {
            if (!WORKSPACE_TREE_CACHE.IsShellLoaded || WORKSPACE_TREE_CACHE_INVALIDATED)
                return;

            UpdateCacheAfterChatDeletedCore(workspaceId, chatId);
        }
        finally
        {
            WORKSPACE_TREE_CACHE_SEMAPHORE.Release();
        }
    }

    /// <summary>Takes a deleted chat out of the cache. The caller holds the cache semaphore.</summary>
    private static void UpdateCacheAfterChatDeletedCore(Guid workspaceId, Guid chatId)
    {
        if (workspaceId == Guid.Empty)
        {
            DeleteChatFromCache(WORKSPACE_TREE_CACHE.TemporaryChats, chatId);
            return;
        }

        if (WORKSPACE_TREE_CACHE.Workspaces.TryGetValue(workspaceId, out var workspace) && workspace.ChatsLoaded)
            DeleteChatFromCache(workspace.Chats, chatId);
    }

    /// <summary>
    /// Moves the cache entry of a chat from the workspace it came from to the one it lives in now.
    /// </summary>
    /// <remarks>
    /// Both happen within one hold of the cache semaphore, so no snapshot shows the chat twice or
    /// not at all. Throwing the whole cache away would get this one chat right as well, but it also
    /// forgets the chats of every workspace loaded so far: the workspace list then shows all of them
    /// empty until the user clicks each one.<br/><br/>
    ///
    /// A target workspace the cache does not know yet is the exception. It appears only when the
    /// workspaces are read from the disk again, which is why the cache is thrown away in that case.
    /// </remarks>
    /// <param name="sourceWorkspaceId">The workspace the chat came from, or Guid.Empty for a temporary chat.</param>
    /// <param name="targetWorkspaceId">The workspace the chat lives in now, or Guid.Empty for a temporary chat.</param>
    /// <param name="chatId">The chat which was moved.</param>
    /// <param name="targetDirectory">The directory of the chat after the move.</param>
    /// <param name="chatName">The name of the chat.</param>
    /// <param name="lastEditTime">When the chat was written last, which orders the chats in the list.</param>
    private static async Task UpdateCacheAfterChatMoved(Guid sourceWorkspaceId, Guid targetWorkspaceId, Guid chatId, string targetDirectory, string chatName, DateTimeOffset lastEditTime)
    {
        await WORKSPACE_TREE_CACHE_SEMAPHORE.WaitAsync();
        try
        {
            if (!WORKSPACE_TREE_CACHE.IsShellLoaded || WORKSPACE_TREE_CACHE_INVALIDATED)
                return;

            if (targetWorkspaceId != Guid.Empty && !WORKSPACE_TREE_CACHE.Workspaces.ContainsKey(targetWorkspaceId))
            {
                WORKSPACE_TREE_CACHE_INVALIDATED = true;
                return;
            }

            UpdateCacheAfterChatDeletedCore(sourceWorkspaceId, chatId);
            UpdateCacheAfterChatStoredCore(targetWorkspaceId, chatId, targetDirectory, chatName, lastEditTime, IsMarkedAsNewChat(targetDirectory));
        }
        finally
        {
            WORKSPACE_TREE_CACHE_SEMAPHORE.Release();
        }
    }

    public static void InvalidateWorkspaceTreeCache()
    {
        WORKSPACE_TREE_CACHE_INVALIDATED = true;
    }

    public static async Task ForceReloadWorkspaceTreeAsync()
    {
        await WORKSPACE_TREE_CACHE_SEMAPHORE.WaitAsync();
        try
        {
            WORKSPACE_TREE_CACHE_INVALIDATED = false;
            WORKSPACE_TREE_CACHE.IsShellLoaded = false;
            await EnsureTreeShellLoadedCoreAsync();
        }
        finally
        {
            WORKSPACE_TREE_CACHE_SEMAPHORE.Release();
        }
    }

    public static async Task<WorkspaceTreeCacheSnapshot> GetOrLoadWorkspaceTreeShellAsync()
    {
        await WORKSPACE_TREE_CACHE_SEMAPHORE.WaitAsync();
        try
        {
            await EnsureTreeShellLoadedCoreAsync();
            var workspaces = WORKSPACE_TREE_CACHE.WorkspaceOrder
                .Where(workspaceId => WORKSPACE_TREE_CACHE.Workspaces.ContainsKey(workspaceId))
                .Select(workspaceId => ToPublicWorkspace(WORKSPACE_TREE_CACHE.Workspaces[workspaceId]))
                .ToList();
            var temporaryChats = WORKSPACE_TREE_CACHE.TemporaryChats.Select(ToPublicChat).ToList();
            return new WorkspaceTreeCacheSnapshot(workspaces, temporaryChats);
        }
        finally
        {
            WORKSPACE_TREE_CACHE_SEMAPHORE.Release();
        }
    }

    public static async Task<IReadOnlyList<WorkspaceTreeChat>> GetWorkspaceChatsAsync(Guid workspaceId, bool forceRefresh = false)
    {
        await WORKSPACE_TREE_CACHE_SEMAPHORE.WaitAsync();
        try
        {
            await EnsureTreeShellLoadedCoreAsync();
            if (!WORKSPACE_TREE_CACHE.Workspaces.TryGetValue(workspaceId, out var workspace))
                return [];

            if (forceRefresh || !workspace.ChatsLoaded)
            {
                workspace.Chats = await ReadWorkspaceChatsCoreAsync(workspaceId, workspace.WorkspacePath);
                workspace.ChatsLoaded = true;
            }

            return workspace.Chats.Select(ToPublicChat).ToList();
        }
        finally
        {
            WORKSPACE_TREE_CACHE_SEMAPHORE.Release();
        }
    }

    /// <summary>
    /// Finds the chats which hold every word of the search, see <see cref="SearchText"/>.
    /// </summary>
    /// <remarks>
    /// Workspaces and chats are found each on their own. A workspace is found when its name holds all
    /// words. A chat is found when they are spread over its own name and what it holds: its messages, sent
    /// or not, the names of its attached files, and its sources. The name of its workspace does not count
    /// for it.
    /// </remarks>
    /// <param name="searchText">What the user typed.</param>
    /// <param name="includeThreadContents">Whether to search the messages too, which have to be read from the disk.</param>
    /// <param name="token">Cancels the search.</param>
    public static async Task<WorkspaceSearchSnapshot> SearchWorkspaceChatsAsync(string searchText, bool includeThreadContents, CancellationToken token = default)
    {
        var terms = SearchText.ParseTerms(searchText);
        if (terms.Count == 0)
            return new([], []);

        List<WorkspaceTreeWorkspace> workspaces;
        List<WorkspaceTreeChat> temporaryChats;

        await WORKSPACE_TREE_CACHE_SEMAPHORE.WaitAsync(token);
        try
        {
            await EnsureTreeShellLoadedCoreAsync();
            workspaces = [];
            foreach (var workspaceId in WORKSPACE_TREE_CACHE.WorkspaceOrder)
            {
                token.ThrowIfCancellationRequested();
                if (!WORKSPACE_TREE_CACHE.Workspaces.TryGetValue(workspaceId, out var workspace))
                    continue;

                if (!workspace.ChatsLoaded)
                {
                    workspace.Chats = await ReadWorkspaceChatsCoreAsync(workspaceId, workspace.WorkspacePath);
                    workspace.ChatsLoaded = true;
                }

                workspaces.Add(ToPublicWorkspace(workspace));
            }

            temporaryChats = WORKSPACE_TREE_CACHE.TemporaryChats.Select(ToPublicChat).ToList();
        }
        finally
        {
            WORKSPACE_TREE_CACHE_SEMAPHORE.Release();
        }

        var matchingWorkspaces = new List<WorkspaceSearchWorkspace>();
        foreach (var workspace in workspaces)
        {
            token.ThrowIfCancellationRequested();

            var isNameMatched = SearchText.MissingTerms(workspace.Name, terms).Count == 0;
            var matchingChats = await SearchChatsAsync(workspace.Chats, terms, includeThreadContents, token);
            if (matchingChats.Count > 0 || isNameMatched)
                matchingWorkspaces.Add(new(workspace.WorkspaceId, workspace.WorkspacePath, workspace.Name, matchingChats, isNameMatched));
        }

        var matchingTemporaryChats = await SearchChatsAsync(temporaryChats, terms, includeThreadContents, token);
        return new(matchingWorkspaces, matchingTemporaryChats);
    }

    public static async Task TryPrefetchRemainingChatsAsync(Func<Guid, Task>? onWorkspaceUpdated = null, CancellationToken token = default)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            Guid? workspaceToPrefetch = null;

            await WORKSPACE_TREE_CACHE_SEMAPHORE.WaitAsync(token);
            try
            {
                await EnsureTreeShellLoadedCoreAsync();
                foreach (var workspaceId in WORKSPACE_TREE_CACHE.WorkspaceOrder)
                {
                    if (WORKSPACE_TREE_CACHE.Workspaces.TryGetValue(workspaceId, out var workspace) && !workspace.ChatsLoaded)
                    {
                        workspaceToPrefetch = workspaceId;
                        break;
                    }
                }
            }
            finally
            {
                WORKSPACE_TREE_CACHE_SEMAPHORE.Release();
            }

            if (workspaceToPrefetch is null)
                return;

            await GetWorkspaceChatsAsync(workspaceToPrefetch.Value);
            if (onWorkspaceUpdated is not null)
            {
                try
                {
                    await onWorkspaceUpdated(workspaceToPrefetch.Value);
                }
                catch (Exception ex)
                {
                    LOG.LogWarning(ex, "Failed to process callback after prefetching workspace '{WorkspaceId}'.", workspaceToPrefetch.Value);
                }
            }

            await Task.Delay(PREFETCH_DELAY_DURATION, token);
        }
    }

    public static async Task AddWorkspaceToCacheAsync(Guid workspaceId, string workspacePath, string workspaceName)
    {
        await WORKSPACE_TREE_CACHE_SEMAPHORE.WaitAsync();
        try
        {
            await EnsureTreeShellLoadedCoreAsync();
            if (WORKSPACE_TREE_CACHE.Workspaces.TryGetValue(workspaceId, out var workspace))
            {
                workspace.WorkspaceName = workspaceName;
                return;
            }

            WORKSPACE_TREE_CACHE.Workspaces[workspaceId] = new WorkspaceCacheEntry
            {
                WorkspaceId = workspaceId,
                WorkspacePath = workspacePath,
                WorkspaceName = workspaceName,
                Chats = [],
                ChatsLoaded = false,
            };
            WORKSPACE_TREE_CACHE.WorkspaceOrder.Add(workspaceId);
        }
        finally
        {
            WORKSPACE_TREE_CACHE_SEMAPHORE.Release();
        }
    }

    public static async Task UpdateWorkspaceNameInCacheAsync(Guid workspaceId, string workspaceName)
    {
        await WORKSPACE_TREE_CACHE_SEMAPHORE.WaitAsync();
        try
        {
            await EnsureTreeShellLoadedCoreAsync();
            if (WORKSPACE_TREE_CACHE.Workspaces.TryGetValue(workspaceId, out var workspace))
                workspace.WorkspaceName = workspaceName;
        }
        finally
        {
            WORKSPACE_TREE_CACHE_SEMAPHORE.Release();
        }
    }

    private static async Task RemoveWorkspaceFromCacheAsync(Guid workspaceId)
    {
        await WORKSPACE_TREE_CACHE_SEMAPHORE.WaitAsync();
        try
        {
            if (!WORKSPACE_TREE_CACHE.IsShellLoaded || WORKSPACE_TREE_CACHE_INVALIDATED)
                return;

            WORKSPACE_TREE_CACHE.Workspaces.Remove(workspaceId);
            WORKSPACE_TREE_CACHE.WorkspaceOrder.Remove(workspaceId);
        }
        finally
        {
            WORKSPACE_TREE_CACHE_SEMAPHORE.Release();
        }
    }

    public static string NormalizeWorkspaceName(string workspaceName) => workspaceName.Trim();

    /// <summary>
    /// The most characters the user may give a workspace, as many as a chat template may have.
    /// </summary>
    /// <remarks>
    /// Only what the user types is checked. A longer name from before the limit, or one an organization's
    /// chat template names, stays as it is: cutting it short would cut the workspace off from the templates
    /// which name it, and the list and its menus end every long name with an ellipsis anyway.
    /// </remarks>
    public const int MAX_WORKSPACE_NAME_LENGTH = 40;

    /// <summary>
    /// Tells why a name the user typed for a workspace is too long, or returns null for one which fits,
    /// see <see cref="MAX_WORKSPACE_NAME_LENGTH"/>.
    /// </summary>
    /// <param name="workspaceName">The name, which counts without the spaces around it.</param>
    public static string? CheckWorkspaceNameLength(string? workspaceName) => NormalizeWorkspaceName(workspaceName ?? string.Empty).Length > MAX_WORKSPACE_NAME_LENGTH
        ? string.Format(I18N.I.Culture, TB("The workspace name must not exceed {0} characters."), MAX_WORKSPACE_NAME_LENGTH)
        : null;

    public static async Task<bool> IsWorkspaceNameExistingAsync(string workspaceName, Guid excludedWorkspaceId = default)
    {
        var normalizedWorkspaceName = NormalizeWorkspaceName(workspaceName);
        if (string.IsNullOrWhiteSpace(normalizedWorkspaceName))
            return false;

        await WORKSPACE_TREE_CACHE_SEMAPHORE.WaitAsync();
        try
        {
            await EnsureTreeShellLoadedCoreAsync();
            return WorkspaceNameExistsCore(normalizedWorkspaceName, excludedWorkspaceId);
        }
        finally
        {
            WORKSPACE_TREE_CACHE_SEMAPHORE.Release();
        }
    }

    public static async Task<Guid> ResolveOrCreateWorkspaceIdByNameAsync(string workspaceName)
    {
        var normalizedWorkspaceName = NormalizeWorkspaceName(workspaceName);
        if (string.IsNullOrWhiteSpace(normalizedWorkspaceName))
            return Guid.Empty;

        var existingWorkspaceId = await FindWorkspaceIdByNameAsync(normalizedWorkspaceName);
        if (existingWorkspaceId != Guid.Empty)
            return existingWorkspaceId;

        var result = await TryCreateWorkspaceAsync(normalizedWorkspaceName);
        if (result.Success)
            return result.Workspace.WorkspaceId;

        return await FindWorkspaceIdByNameAsync(normalizedWorkspaceName);
    }

    /// <summary>
    /// Finds a workspace by its name, without creating it.
    /// </summary>
    /// <param name="workspaceName">The name of the workspace, compared without surrounding blanks and regardless of case.</param>
    /// <returns>The ID of the workspace, or Guid.Empty when there is none of that name.</returns>
    public static async Task<Guid> FindWorkspaceIdByNameAsync(string workspaceName)
    {
        var normalizedWorkspaceName = NormalizeWorkspaceName(workspaceName);
        if (string.IsNullOrWhiteSpace(normalizedWorkspaceName))
            return Guid.Empty;

        await WORKSPACE_TREE_CACHE_SEMAPHORE.WaitAsync();
        try
        {
            await EnsureTreeShellLoadedCoreAsync();

            var existingWorkspace = WORKSPACE_TREE_CACHE.Workspaces.Values.FirstOrDefault(workspace =>
                string.Equals(workspace.WorkspaceName.Trim(), normalizedWorkspaceName, StringComparison.OrdinalIgnoreCase));
            return existingWorkspace?.WorkspaceId ?? Guid.Empty;
        }
        finally
        {
            WORKSPACE_TREE_CACHE_SEMAPHORE.Release();
        }
    }

    /// <summary>
    /// Finds the stored new chat of a place, see ChatThread.IsNewChat.
    /// </summary>
    /// <remarks>
    /// A place has at most one new chat. Should there be more, e.g., after a backup was restored, the
    /// one changed last counts; the others stay in the list until the user sends or deletes them.
    /// </remarks>
    /// <param name="workspaceId">The workspace, or Guid.Empty for the chats outside of workspaces.</param>
    /// <returns>Where the chat lies, or null when the place has no stored new chat.</returns>
    public static async Task<LoadChat?> FindStoredNewChatAsync(Guid workspaceId)
    {
        var chats = workspaceId == Guid.Empty
            ? (await GetOrLoadWorkspaceTreeShellAsync()).TemporaryChats
            : await GetWorkspaceChatsAsync(workspaceId);

        return chats
            .Where(chat => chat.IsNewChat)
            .OrderByDescending(chat => chat.LastEditTime)
            .Select(chat => (LoadChat?)new LoadChat(chat.WorkspaceId, chat.ChatId))
            .FirstOrDefault();
    }

    /// <summary>
    /// Opens or creates the workspace a chat template keeps its chats in, by its name.
    /// </summary>
    /// <remarks>
    /// Both the chat page and assistant chat launchers come here, so that a chat finds the workspace
    /// of its template the same way wherever it starts. Unlike a workspace a launcher names itself,
    /// a failure stops nothing: like everything else a chat template names, a workspace which cannot
    /// be used leaves the chat to start as it would without the template, i.e., without a workspace.
    /// The failure is logged here, once, so the callers need no handling of their own.
    /// </remarks>
    /// <param name="workspaceName">The name of the workspace, as the chat template names it.</param>
    /// <param name="chatTemplateName">The name of the chat template, for the log.</param>
    /// <returns>The ID of the workspace, or Guid.Empty when it can be neither opened nor created.</returns>
    public static async Task<Guid> ResolveOrCreateChatTemplateWorkspaceAsync(string workspaceName, string chatTemplateName)
    {
        try
        {
            var workspaceId = await ResolveOrCreateWorkspaceIdByNameAsync(workspaceName);
            if (workspaceId == Guid.Empty)
                LOG.LogWarning("The workspace '{WorkspaceName}' of the chat template '{ChatTemplateName}' could not be opened or created. The chat starts without a workspace.", workspaceName, chatTemplateName);

            return workspaceId;
        }
        catch (Exception exception)
        {
            LOG.LogError(exception, "The workspace '{WorkspaceName}' of the chat template '{ChatTemplateName}' could not be opened or created. The chat starts without a workspace.", workspaceName, chatTemplateName);
            return Guid.Empty;
        }
    }

    public static async Task<TryCreateWorkspaceResult> TryCreateWorkspaceAsync(string workspaceName)
    {
        var normalizedWorkspaceName = NormalizeWorkspaceName(workspaceName);
        if (string.IsNullOrWhiteSpace(normalizedWorkspaceName))
            return new(false, default);

        await WORKSPACE_TREE_CACHE_SEMAPHORE.WaitAsync();
        try
        {
            await EnsureTreeShellLoadedCoreAsync();
            if (WorkspaceNameExistsCore(normalizedWorkspaceName))
                return new(false, default);

            var workspaceId = Guid.NewGuid();
            var workspacePath = Path.Join(WorkspaceRootDirectory, workspaceId.ToString());
            Directory.CreateDirectory(workspacePath);

            var workspaceNamePath = Path.Join(workspacePath, "name");
            await File.WriteAllTextAsync(workspaceNamePath, normalizedWorkspaceName, Encoding.UTF8);

            //
            // The workspace directory was created just now, so there are no chats to read from it.
            // Counting them as loaded lets a chat moved into the new workspace show up there right
            // away, instead of only after the user clicked the workspace:
            //
            var workspace = new WorkspaceCacheEntry
            {
                WorkspaceId = workspaceId,
                WorkspacePath = workspacePath,
                WorkspaceName = normalizedWorkspaceName,
                Chats = [],
                ChatsLoaded = true,
            };
            WORKSPACE_TREE_CACHE.Workspaces[workspaceId] = workspace;
            WORKSPACE_TREE_CACHE.WorkspaceOrder.Add(workspaceId);

            return new(true, ToPublicWorkspace(workspace));
        }
        finally
        {
            WORKSPACE_TREE_CACHE_SEMAPHORE.Release();
        }
    }

    public static async Task<bool> RenameWorkspaceAsync(Guid workspaceId, string workspaceName)
    {
        var normalizedWorkspaceName = NormalizeWorkspaceName(workspaceName);
        if (string.IsNullOrWhiteSpace(normalizedWorkspaceName))
            return false;

        await WORKSPACE_TREE_CACHE_SEMAPHORE.WaitAsync();
        try
        {
            await EnsureTreeShellLoadedCoreAsync();
            if (!WORKSPACE_TREE_CACHE.Workspaces.TryGetValue(workspaceId, out var workspace))
                return false;

            var workspaceNamePath = Path.Join(workspace.WorkspacePath, "name");
            if (string.Equals(workspace.WorkspaceName.Trim(), normalizedWorkspaceName, StringComparison.OrdinalIgnoreCase))
            {
                await File.WriteAllTextAsync(workspaceNamePath, normalizedWorkspaceName, Encoding.UTF8);
                workspace.WorkspaceName = normalizedWorkspaceName;
                return true;
            }

            if (WorkspaceNameExistsCore(normalizedWorkspaceName, workspaceId))
                return false;

            await File.WriteAllTextAsync(workspaceNamePath, normalizedWorkspaceName, Encoding.UTF8);
            workspace.WorkspaceName = normalizedWorkspaceName;

            return true;
        }
        finally
        {
            WORKSPACE_TREE_CACHE_SEMAPHORE.Release();
        }
    }
    
    /// <summary>
    /// Whether the given workspace exists on the disk.
    /// </summary>
    /// <remarks>
    /// The temporary chats belong to no workspace, so for them, the empty ID, this is always true.
    /// </remarks>
    /// <param name="workspaceId">The workspace to look for.</param>
    public static bool IsWorkspaceExisting(Guid workspaceId) => workspaceId == Guid.Empty || Directory.Exists(Path.Join(WorkspaceRootDirectory, workspaceId.ToString()));

    /// <summary>
    /// Reads where every chat on the disk lies: in which workspace, or among the temporary chats.
    /// </summary>
    /// <remarks>
    /// Only the directories are read, no thread, so this stays fast with many chats.
    /// </remarks>
    /// <returns>The workspace of every chat by its ID, Guid.Empty for a temporary chat.</returns>
    public static IReadOnlyDictionary<Guid, Guid> ReadAllChatLocations()
    {
        var chatLocations = new Dictionary<Guid, Guid>();
        if (Directory.Exists(WorkspaceRootDirectory))
        {
            foreach (var workspacePath in Directory.EnumerateDirectories(WorkspaceRootDirectory))
            {
                if (!Guid.TryParse(Path.GetFileName(workspacePath), out var workspaceId))
                    continue;

                foreach (var chatId in ReadChatIdsOfWorkspace(workspaceId))
                    chatLocations[chatId] = workspaceId;
            }
        }

        if (Directory.Exists(TemporaryChatsRootDirectory))
        {
            foreach (var chatPath in Directory.EnumerateDirectories(TemporaryChatsRootDirectory))
                if (Guid.TryParse(Path.GetFileName(chatPath), out var chatId))
                    chatLocations[chatId] = Guid.Empty;
        }

        return chatLocations;
    }

    /// <summary>
    /// Reads the IDs of the chats the given workspace holds on the disk.
    /// </summary>
    /// <param name="workspaceId">The workspace to read.</param>
    /// <returns>The IDs of its chats; none when the workspace does not exist.</returns>
    public static IReadOnlyList<Guid> ReadChatIdsOfWorkspace(Guid workspaceId)
    {
        var workspacePath = Path.Join(WorkspaceRootDirectory, workspaceId.ToString());
        if (!Directory.Exists(workspacePath))
            return [];

        var chatIds = new List<Guid>();
        foreach (var chatPath in Directory.EnumerateDirectories(workspacePath))
            if (Guid.TryParse(Path.GetFileName(chatPath), out var chatId))
                chatIds.Add(chatId);

        return chatIds;
    }

    public static bool IsChatExisting(LoadChat loadChat)
    {
        var chatPath = loadChat.WorkspaceId == Guid.Empty
            ? Path.Join(SettingsManager.DataDirectory, "tempChats", loadChat.ChatId.ToString())
            : Path.Join(SettingsManager.DataDirectory, "workspaces", loadChat.WorkspaceId.ToString(), loadChat.ChatId.ToString());

        return Directory.Exists(chatPath);
    }

    /// <summary>
    /// Stores a chat, unless another operation holds its lock for longer than the semaphore timeout.
    /// </summary>
    /// <param name="chat">The chat to store.</param>
    /// <returns>True when the chat was written; false when the operation was skipped to avoid a race.</returns>
    public static async Task<bool> StoreChatAsync(ChatThread chat)
    {
        var (acquired, semaphore) = await TryAcquireChatSemaphoreAsync(chat.WorkspaceId, chat.ChatId, nameof(StoreChatAsync));
        if (!acquired)
            return false;

        try
        {
            var chatDirectory = chat.WorkspaceId == Guid.Empty
                ? Path.Join(SettingsManager.DataDirectory, "tempChats", chat.ChatId.ToString())
                : Path.Join(SettingsManager.DataDirectory, "workspaces", chat.WorkspaceId.ToString(), chat.ChatId.ToString());

            Directory.CreateDirectory(chatDirectory);

            FinalizeStagedAttachments(chat, chatDirectory);
            await StoreChatFilesAsync(chat, chatDirectory);

            var newChatMarkerPath = Path.Join(chatDirectory, NEW_CHAT_MARKER_FILE);
            if (chat.IsNewChat)
                await File.WriteAllTextAsync(newChatMarkerPath, string.Empty);
            else if (File.Exists(newChatMarkerPath))
                File.Delete(newChatMarkerPath);

            var lastEditTime = File.GetLastWriteTimeUtc(Path.Join(chatDirectory, "thread.json"));
            await UpdateCacheAfterChatStored(chat.WorkspaceId, chat.ChatId, chatDirectory, chat.Name, lastEditTime, chat.IsNewChat);
            return true;
        }
        finally
        {
            semaphore.Release();
        }
    }

    /// <summary>
    /// Copies a chat into a new chat of the same workspace, including the files of its managed attachments,
    /// after asking the user for the name of the copy.
    /// </summary>
    /// <param name="dialogService">Used to ask for the name.</param>
    /// <param name="sourceChat">The chat to copy. Its own files and state stay untouched.</param>
    /// <param name="lastContent">The message of the chat with which the copy ends, or null to copy the whole chat.</param>
    /// <returns>The persisted copy. Null when the user canceled the question, in which case nothing was copied.</returns>
    /// <remarks>
    /// This is the one place that asks for the name of a copy, so every way of copying a chat
    /// suggests the same name and words the question the same way.<br/><br/>
    ///
    /// The copy is written before it is returned, so the caller may open it right away. Runtime-only
    /// state of the source is not part of the copy: it is rebuilt when the copy gets loaded. When
    /// the copy cannot be written, nothing of it stays behind and the error reaches the caller.
    /// </remarks>
    public static async Task<ChatThread?> CopyChatAsync(IDialogService dialogService, ChatThread sourceChat, IContent? lastContent = null)
    {
        var sourceName = string.IsNullOrWhiteSpace(sourceChat.Name) ? TB("Unnamed chat") : sourceChat.Name;
        var dialogParameters = new DialogParameters<SingleInputDialog>
        {
            { x => x.Message, string.Format(TA("Please enter a name for the copy of your chat '{0}':"), sourceName) },
            { x => x.InputHeaderText, TB("Chat Name") },
            { x => x.UserInput, string.Format(TB("Copy of {0}"), sourceName) },
            { x => x.ConfirmText, TB("Copy") },
            { x => x.ConfirmColor, Color.Info },
            { x => x.AllowEmptyInput, false },
            { x => x.EmptyInputErrorMessage, TA("Please enter a chat name.") },
        };

        var dialogReference = await dialogService.ShowAsync<SingleInputDialog>(TB("Copy Chat"), dialogParameters, Dialogs.DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        if (dialogResult is null || dialogResult.Canceled)
            return null;

        return await CopyChatAsync(sourceChat, (dialogResult.Data as string)!, lastContent is null ? null : copy => KeepMessagesUpTo(copy, sourceChat, lastContent));
    }

    /// <summary>
    /// Copies a chat in memory, as it would be stored and read back, so that the copy shares nothing with the original.
    /// </summary>
    /// <remarks>
    /// Keeps the ID and the name; only what is stored with a chat comes along, as when it is loaded.
    /// Files stay where they are: the copy refers to the same ones.
    /// </remarks>
    /// <param name="chat">The chat to copy. It stays untouched.</param>
    /// <returns>The copy.</returns>
    internal static ChatThread CloneChat(ChatThread chat)
    {
        var serializedChat = JsonSerializer.Serialize(chat, JSON_OPTIONS);
        return JsonSerializer.Deserialize<ChatThread>(serializedChat, JSON_OPTIONS) ?? throw new InvalidOperationException("The chat could not be copied.");
    }

    /// <summary>
    /// Copies a chat into a new chat of the same workspace, including its managed transcript files.
    /// </summary>
    /// <remarks>
    /// A caller which wants the copy to differ from the original, such as compressing a chat, see
    /// ChatCompression.TurnIntoContinuation, or continuing it from an earlier message, see
    /// KeepMessagesUpTo, changes it before anything of it is written: only the
    /// transcripts the changed copy still refers to are copied, and the copy reaches the disk only
    /// once, as it is meant to be. When the change fails, nothing of the copy stays behind.
    /// </remarks>
    /// <param name="sourceChat">The chat to copy. Its own files and state stay untouched.</param>
    /// <param name="name">The name of the copy.</param>
    /// <param name="reshape">Changes the copy before it is stored, or null to keep it as the original is.</param>
    /// <returns>The persisted copy.</returns>
    internal static async Task<ChatThread> CopyChatAsync(ChatThread sourceChat, string name, Action<ChatThread>? reshape = null)
    {
        var copiedChat = CloneChat(sourceChat) with
        {
            ChatId = Guid.NewGuid(),
            Name = name,
        };

        var targetDirectory = GetChatDirectory(copiedChat.WorkspaceId, copiedChat.ChatId);
        try
        {
            reshape?.Invoke(copiedChat);
            CopyManagedAttachments(copiedChat, targetDirectory);

            //
            // Storing is skipped instead of failing when the chat lock cannot be taken. For a copy
            // that must not pass as success: the caller would open a chat which is not on disk,
            // while the attachment files copied above would stay behind as orphans.
            //
            if (!await StoreChatAsync(copiedChat))
                throw new IOException($"The copied chat could not be stored: '{targetDirectory}'.");

            // The copy refers to the same entries as its original, and gets entries of its own, so that deleting either chat leaves the other whole:
            await ChatProvenance.CopyChatAsync(sourceChat.ChatId, copiedChat.ChatId);
            return copiedChat;
        }
        catch
        {
            if (Directory.Exists(targetDirectory))
                Directory.Delete(targetDirectory, true);

            InvalidateWorkspaceTreeCache();
            throw;
        }
    }

    /// <summary>
    /// Cuts the copy of a chat back to a message of its original, as a rollback would, see
    /// ChatThread.RollBackTo. From an answer, the copy ends with that answer. From a prompt, it ends with
    /// the answer before, and the prompt waits in the composer of the copy, as when editing the last
    /// prompt, see ChatThread.RemoveForEditing: in place of the message the original waits with. Unlike the
    /// rollback, nothing deletes a file: the files of the later messages belong to the original.
    /// </summary>
    /// <param name="copiedChat">The copy, which holds the same messages in the same order as its original.</param>
    /// <param name="sourceChat">The original.</param>
    /// <param name="lastContent">The message of the original from which the copy continues.</param>
    internal static void KeepMessagesUpTo(ChatThread copiedChat, ChatThread sourceChat, IContent lastContent)
    {
        var sourceBlocks = sourceChat.Blocks.OrderBy(x => x.Time).ToList();
        var lastIndex = sourceBlocks.FindIndex(block => ReferenceEquals(block.Content, lastContent));
        if (lastIndex < 0)
            return;

        var copiedBlocks = copiedChat.Blocks.OrderBy(x => x.Time).ToList();
        var laterBlocks = copiedBlocks.Skip(lastIndex + 1).ToList();
        foreach (var block in laterBlocks)
            copiedChat.Blocks.Remove(block);

        var isFromPrompt = sourceBlocks[lastIndex].Role is ChatRole.USER && copiedBlocks[lastIndex].Content is not null;
        if (isFromPrompt)
        {
            copiedChat.Draft = new();
            copiedChat.RemoveForEditing(copiedBlocks[lastIndex].Content!);
        }

        if (laterBlocks.Count is 0 && !isFromPrompt)
            return;

        // Both describe the last retrieval, not a certain message, as for the rollback:
        copiedChat.AugmentedData = string.Empty;
        copiedChat.AISelectedDataSources = [];
    }

    private static void CopyManagedAttachments(ChatThread chat, string targetChatDirectory)
    {
        var copiedPaths = new Dictionary<string, ManagedAttachment>(PathTools.COMPARER);
        chat.ReplaceAttachments(attachment => attachment is ManagedAttachment managed
            ? CopyManagedAttachment(chat, managed, targetChatDirectory, copiedPaths)
            : attachment);
    }

    /// <summary>
    /// Gives a chat its own copy of the file of a managed attachment, in the folder of its kind.
    /// </summary>
    /// <param name="chat">The chat which gets the copy, and which names the file.</param>
    /// <param name="source">The attachment to copy.</param>
    /// <param name="targetChatDirectory">The directory of the chat.</param>
    /// <param name="copiedPaths">The copies made so far, by the full path of their source, so that a file named twice is copied once.</param>
    /// <returns>The attachment of the copy, or the source itself when its path is no path at all.</returns>
    internal static ManagedAttachment CopyManagedAttachment(
        ChatThread chat,
        ManagedAttachment source,
        string targetChatDirectory,
        Dictionary<string, ManagedAttachment> copiedPaths)
    {
        //
        // A thread which was edited outside the app may name a path which is not a path at all.
        // Such an attachment keeps pointing at whatever the source named: it is already broken in
        // the source chat, and letting it take the whole copy down would be worse.
        //
        string sourcePath;
        try
        {
            sourcePath = Path.GetFullPath(source.FilePath);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            LOG.LogWarning(e, "Could not resolve the attachment path '{FilePath}' while copying chat '{ChatId}'. The attachment is kept as it is.", source.FilePath, chat.ChatId);
            return source;
        }

        if (copiedPaths.TryGetValue(sourcePath, out var existingCopy))
            return existingCopy;

        var targetDirectory = source.GetDirectoryIn(targetChatDirectory);
        Directory.CreateDirectory(targetDirectory);
        var targetPath = NextManagedPath(chat, source, targetDirectory);
        if (File.Exists(sourcePath))
            File.Copy(sourcePath, targetPath);

        // The copy of the file holds the same text, so it keeps the entry of the text it was sent with:
        var copiedAttachment = source.KeptAt(targetPath);
        copiedPaths[sourcePath] = copiedAttachment;
        return copiedAttachment;
    }

    /// <summary>Creates a transcript atomically inside an already persisted chat.</summary>
    /// <param name="chat">Persisted chat that owns the transcript counter.</param>
    /// <param name="originalPath">Original media path.</param>
    /// <param name="transcript">Provider transcript.</param>
    /// <returns>The chat-owned managed attachment.</returns>
    public static async Task<ManagedTranscriptAttachment> CreateManagedTranscriptAsync(ChatThread chat, string originalPath, string transcript)
    {
        var (acquired, semaphore) = await TryAcquireChatSemaphoreAsync(chat.WorkspaceId, chat.ChatId, nameof(CreateManagedTranscriptAsync));
        if (!acquired)
            throw new IOException("The chat transcript directory is busy.");

        try
        {
            var chatDirectory = GetChatDirectory(chat.WorkspaceId, chat.ChatId);
            if (!Directory.Exists(chatDirectory))
                throw new DirectoryNotFoundException($"The owning chat directory does not exist: '{chatDirectory}'.");
            
            var transcriptDirectory = ManagedTranscriptAttachment.GetTranscriptDirectory(chatDirectory);
            Directory.CreateDirectory(transcriptDirectory);
            ReconcileTranscriptCounter(chat, transcriptDirectory);
            
            var targetPath = NextTranscriptPath(chat, transcriptDirectory, Path.GetFileName(originalPath));
            return await ManagedTranscriptAttachment.CreateAtomicAsync(targetPath, Path.GetFileName(originalPath), transcript);
        }
        finally
        {
            semaphore.Release();
        }
    }

    /// <summary>
    /// Moves a chat, together with its directory, into another workspace.
    /// </summary>
    /// <param name="chat">The chat to move, as it stands in memory. It gets the new workspace and the new paths of its attachments.</param>
    /// <param name="targetWorkspaceId">The workspace to move the chat into.</param>
    /// <param name="storeUnsavedChanges">True stores the chat as it stands in memory in its new place, the way chats are stored automatically. False moves the chat as it was stored last, and the chat in memory only follows.</param>
    /// <remarks>
    /// Whoever stores chats manually decides with the save button what reaches the disk. Moving such a
    /// chat therefore must neither store what the user did not save nor throw it away: the stored chat
    /// moves, and what the user did not save stays in memory, unsaved as before, until they save it in
    /// its new place.
    /// </remarks>
    public static async Task MoveChatAsync(ChatThread chat, Guid targetWorkspaceId, bool storeUnsavedChanges)
    {
        if (chat.WorkspaceId == targetWorkspaceId)
            return;

        var sourceWorkspaceId = chat.WorkspaceId;
        var sourceDirectory = GetChatDirectory(sourceWorkspaceId, chat.ChatId);
        var targetDirectory = GetChatDirectory(targetWorkspaceId, chat.ChatId);
        var sourceSemaphore = GetChatSemaphore(sourceWorkspaceId, chat.ChatId);
        var targetSemaphore = GetChatSemaphore(targetWorkspaceId, chat.ChatId);
        // Always acquire both workspace/chat locks in canonical workspace-ID order. This prevents
        // opposing moves of the same chat from waiting on one another with reversed lock order.
        var orderedSemaphores = string.CompareOrdinal(sourceWorkspaceId.ToString("N"), targetWorkspaceId.ToString("N")) <= 0
            ? new[] { sourceSemaphore, targetSemaphore }
            : new[] { targetSemaphore, sourceSemaphore };
        
        await orderedSemaphores[0].WaitAsync();
        await orderedSemaphores[1].WaitAsync();
        
        var moved = false;

        // What is written in the new place: the chat in memory, or the one stored last.
        ChatThread? movedChat = null;
        try
        {
            if (!Directory.Exists(sourceDirectory))
                throw new DirectoryNotFoundException($"The source chat directory does not exist: '{sourceDirectory}'.");
            
            // Only the workspace parent is created here. Directory.Move requires the chat target
            // directory itself not to exist so an existing destination is never merged silently.
            var targetWorkspaceDirectory = Path.GetDirectoryName(targetDirectory)!;
            Directory.CreateDirectory(targetWorkspaceDirectory);
            if (Directory.Exists(targetDirectory))
                throw new IOException($"The target chat directory already exists: '{targetDirectory}'.");

            Directory.Move(sourceDirectory, targetDirectory);
            moved = true;
            
            movedChat = storeUnsavedChanges ? chat : await ReadMovedChatAsync(targetDirectory);
            UpdateAttachmentPathsAfterMove(movedChat, sourceDirectory, targetDirectory);
            movedChat.WorkspaceId = targetWorkspaceId;
            
            FinalizeStagedAttachments(movedChat, targetDirectory);
            await StoreChatFilesAsync(movedChat, targetDirectory);

            var lastEditTime = File.GetLastWriteTimeUtc(Path.Join(targetDirectory, "thread.json"));
            await UpdateCacheAfterChatMoved(sourceWorkspaceId, targetWorkspaceId, chat.ChatId, targetDirectory, movedChat.Name, lastEditTime);

            // The chat in memory follows, with whatever the user did not save, which stays unsaved:
            if (!ReferenceEquals(movedChat, chat))
            {
                UpdateAttachmentPathsAfterMove(chat, sourceDirectory, targetDirectory);
                chat.WorkspaceId = targetWorkspaceId;
            }
        }
        catch
        {
            if (moved)
            {
                try
                {
                    if (movedChat is not null)
                    {
                        UpdateAttachmentPathsAfterMove(movedChat, targetDirectory, sourceDirectory);
                        movedChat.WorkspaceId = sourceWorkspaceId;
                    }

                    if (Directory.Exists(targetDirectory) && !Directory.Exists(sourceDirectory))
                        Directory.Move(targetDirectory, sourceDirectory);

                    if (movedChat is not null && Directory.Exists(sourceDirectory))
                        await StoreChatFilesAsync(movedChat, sourceDirectory);
                }
                catch (Exception rollbackError)
                {
                    LOG.LogError(rollbackError, "Could not roll back moving chat '{ChatId}' to workspace '{WorkspaceId}'.", chat.ChatId, targetWorkspaceId);
                }
            }

            // After a failed move, it is unclear where the chat ended up, so the cache reads it from the disk again:
            InvalidateWorkspaceTreeCache();
            throw;
        }
        finally
        {
            orderedSemaphores[1].Release();
            orderedSemaphores[0].Release();
        }
    }

    /// <summary>Reads the chat as it was stored last, from the directory it was just moved to.</summary>
    /// <remarks>Its paths still point to where the chat was before the move.</remarks>
    private static async Task<ChatThread> ReadMovedChatAsync(string chatDirectory)
    {
        var chatData = await File.ReadAllTextAsync(Path.Join(chatDirectory, "thread.json"), Encoding.UTF8);
        return JsonSerializer.Deserialize<ChatThread>(chatData, JSON_OPTIONS) ?? throw new InvalidDataException($"The stored chat could not be read: '{chatDirectory}'.");
    }

    /// <summary>Stores the name and the thread of a chat into its directory.</summary>
    /// <remarks>
    /// Both files are written atomically: a crash of AI Studio while storing leaves each of them as it was before,
    /// never half written. The thread keeps its UTF-8 byte order mark, the name has none, as before.
    /// </remarks>
    /// <param name="chat">The chat to store.</param>
    /// <param name="chatDirectory">The directory of the chat, which has to exist.</param>
    private static async Task StoreChatFilesAsync(ChatThread chat, string chatDirectory)
    {
        await AtomicFile.WriteTextAsync(Path.Join(chatDirectory, "name"), chat.Name, new UTF8Encoding(false), CancellationToken.None, logger: LOG);
        await AtomicFile.WriteTextAsync(Path.Join(chatDirectory, "thread.json"), JsonSerializer.Serialize(chat, JSON_OPTIONS), Encoding.UTF8, CancellationToken.None, logger: LOG);
    }

    /// <summary>Rewrites absolute file paths after moving the complete chat directory.</summary>
    /// <remarks>
    /// The transcripts of the message not sent yet live in the chat directory as well. Left with
    /// their old paths, the draft points at a directory which is gone after the move, and the
    /// transcripts would never reach the message. ChatThread.RewriteFilePaths takes the draft along.
    /// </remarks>
    private static void UpdateAttachmentPathsAfterMove(ChatThread chat, string sourceDirectory, string targetDirectory) =>
        chat.RewriteFilePaths(path => RelocatePath(path, sourceDirectory, targetDirectory));

    /// <summary>
    /// Gives an attachment the path it has after its chat moved into another workspace.
    /// </summary>
    /// <remarks>
    /// Moving a chat moves its whole directory, and with it every file inside, such as the
    /// transcripts of audio and video files. Whatever still refers to such a file needs its new path:
    /// the messages and the draft of the chat, which the move takes care of itself, and the composer
    /// of the open chat, which is what this is for. An attachment outside the chat directory stays as
    /// it is.
    /// </remarks>
    /// <param name="attachment">The attachment as it was before the move.</param>
    /// <param name="chatId">The chat which was moved.</param>
    /// <param name="sourceWorkspaceId">The workspace the chat came from, or Guid.Empty for a temporary chat.</param>
    /// <param name="targetWorkspaceId">The workspace the chat lives in now, or Guid.Empty for a temporary chat.</param>
    /// <returns>The attachment with its new path, or the attachment itself when the move did not touch its file.</returns>
    public static FileAttachment RelocateAttachmentAfterMove(FileAttachment attachment, Guid chatId, Guid sourceWorkspaceId, Guid targetWorkspaceId) =>
        RelocateAttachment(attachment, GetChatDirectory(sourceWorkspaceId, chatId), GetChatDirectory(targetWorkspaceId, chatId));

    /// <summary>Gives an attachment inside a moved directory its path in the target directory.</summary>
    private static FileAttachment RelocateAttachment(FileAttachment attachment, string sourceDirectory, string targetDirectory)
    {
        var movedPath = RelocatePath(attachment.FilePath, sourceDirectory, targetDirectory);
        return movedPath == attachment.FilePath ? attachment : attachment.WithFilePath(movedPath);
    }

    /// <summary>Gives a path inside a moved directory its place in the target directory, and leaves every other path as it is.</summary>
    private static string RelocatePath(string path, string sourceDirectory, string targetDirectory)
    {
        if (!PathTools.IsInsideDirectory(sourceDirectory, path))
            return path;

        return Path.Combine(targetDirectory, Path.GetRelativePath(sourceDirectory, path));
    }

    /// <summary>
    /// Moves the managed attachments of a chat which still wait in the staging area into the chat directory.
    /// </summary>
    /// <remarks>
    /// An attachment waits there when its chat was not stored yet when the attachment was made. The draft
    /// counts as well: leaving a new chat stores it along with the message the user started in it, and
    /// the next start of AI Studio empties the staging area. An attachment of the draft left behind there
    /// would be gone, while the stored draft still pointed at it.
    /// </remarks>
    private static void FinalizeStagedAttachments(ChatThread chat, string chatDirectory)
    {
        ReconcileTranscriptCounter(chat, ManagedTranscriptAttachment.GetTranscriptDirectory(chatDirectory));
        ReconcileWebDocumentCounter(chat, ManagedWebDocumentAttachment.GetWebDocumentDirectory(chatDirectory));
        chat.ReplaceAttachments(attachment => attachment is ManagedAttachment { IsStaged: true } staged && File.Exists(staged.FilePath)
            ? FinalizeStagedAttachment(chat, staged, chatDirectory)
            : attachment);
    }

    /// <summary>Moves one staged attachment into the folder of its kind in the directory of its chat.</summary>
    private static ManagedAttachment FinalizeStagedAttachment(ChatThread chat, ManagedAttachment staged, string chatDirectory)
    {
        var targetDirectory = staged.GetDirectoryIn(chatDirectory);
        Directory.CreateDirectory(targetDirectory);
        var targetPath = NextManagedPath(chat, staged, targetDirectory);

        File.Move(staged.FilePath, targetPath);
        var sourceDirectory = Path.GetDirectoryName(staged.FilePath);
        if (sourceDirectory is not null && Directory.Exists(sourceDirectory) && !Directory.EnumerateFileSystemEntries(sourceDirectory).Any())
            Directory.Delete(sourceDirectory);

        // The file holds the same text as before, so it keeps the entry of the text it was sent with:
        return staged.KeptAt(targetPath);
    }

    /// <summary>Raises the persisted counter to the highest transcript suffix found chat-wide.</summary>
    private static void ReconcileTranscriptCounter(ChatThread chat, string transcriptDirectory)
    {
        if (!Directory.Exists(transcriptDirectory))
            return;
        
        ulong highest = 0;
        foreach (var path in Directory.EnumerateFiles(transcriptDirectory, "*-transcript-*.md", SearchOption.TopDirectoryOnly))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            var marker = name.LastIndexOf("-transcript-", StringComparison.Ordinal);
            
            if (marker >= 0 && ulong.TryParse(name[(marker + "-transcript-".Length)..], out var number))
                highest = Math.Max(highest, number);
        }
        
        chat.LastMediaTranscriptNumber = Math.Max(chat.LastMediaTranscriptNumber, highest);
    }

    /// <summary>Allocates the next path for the file of a managed attachment in one chat, as its kind names its files.</summary>
    private static string NextManagedPath(ChatThread chat, ManagedAttachment attachment, string directory) => attachment switch
    {
        ManagedTranscriptAttachment transcript => NextTranscriptPath(chat, directory, transcript.OriginalFileName),
        ManagedWebDocumentAttachment webDocument => NextWebDocumentPath(chat, directory, webDocument.Title, Path.GetExtension(webDocument.FilePath)),
        _ => throw new NotSupportedException($"AI Studio cannot name the file of a managed attachment of the kind '{attachment.GetType().Name}'."),
    };

    /// <summary>Allocates the next globally monotonic transcript path for one chat.</summary>
    private static string NextTranscriptPath(ChatThread chat, string transcriptDirectory, string originalFileName)
    {
        string targetPath;
        do
        {
            chat.LastMediaTranscriptNumber++;
            var stem = ManagedTranscriptAttachment.NormalizeOriginalStem(originalFileName);
            targetPath = Path.Combine(transcriptDirectory, $"{stem}-transcript-{chat.LastMediaTranscriptNumber:D4}.md");
        } while (File.Exists(targetPath));
        
        return targetPath;
    }

    /// <summary>Raises the persisted counter to the highest number of a document the AI loaded from the web, found chat-wide.</summary>
    private static void ReconcileWebDocumentCounter(ChatThread chat, string webDocumentDirectory)
    {
        if (!Directory.Exists(webDocumentDirectory))
            return;

        ulong highest = 0;
        foreach (var path in Directory.EnumerateFiles(webDocumentDirectory, "*-*", SearchOption.TopDirectoryOnly))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            var marker = name.LastIndexOf('-');

            if (marker >= 0 && ulong.TryParse(name[(marker + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                highest = Math.Max(highest, number);
        }

        chat.LastWebDocumentNumber = Math.Max(chat.LastWebDocumentNumber, highest);
    }

    /// <summary>Allocates the next globally monotonic path for a document the AI loaded from the web, in one chat.</summary>
    /// <param name="chat">The chat, which counts the documents.</param>
    /// <param name="webDocumentDirectory">The directory of the documents in the chat.</param>
    /// <param name="title">The title of the document, which names the file.</param>
    /// <param name="extension">The extension of the file, with its dot, which tells the type of the document.</param>
    private static string NextWebDocumentPath(ChatThread chat, string webDocumentDirectory, string title, string extension)
    {
        var stem = ManagedWebDocumentAttachment.NormalizeTitleStem(title, extension);
        string targetPath;
        do
        {
            chat.LastWebDocumentNumber++;
            targetPath = Path.Combine(webDocumentDirectory, $"{stem}-{chat.LastWebDocumentNumber:D4}{extension}");
        } while (File.Exists(targetPath));

        return targetPath;
    }

    /// <summary>Returns the canonical storage directory for a chat identity.</summary>
    public static string GetChatDirectory(Guid workspaceId, Guid chatId) => workspaceId == Guid.Empty
        ? Path.Join(SettingsManager.DataDirectory, "tempChats", chatId.ToString())
        : Path.Join(SettingsManager.DataDirectory, "workspaces", workspaceId.ToString(), chatId.ToString());

    /// <summary>
    /// Reads when a chat was last written to the disk.
    /// </summary>
    /// <returns>The moment, or null when the chat has no file.</returns>
    public static DateTimeOffset? GetChatWrittenAt(Guid workspaceId, Guid chatId)
    {
        var chatPath = Path.Join(GetChatDirectory(workspaceId, chatId), "thread.json");
        return File.Exists(chatPath) ? new DateTimeOffset(File.GetLastWriteTimeUtc(chatPath)) : null;
    }

    public static async Task<ChatThread?> LoadChatAsync(LoadChat loadChat)
    {
        var (acquired, semaphore) = await TryAcquireChatSemaphoreAsync(loadChat.WorkspaceId, loadChat.ChatId, nameof(LoadChatAsync));
        if (!acquired)
            return null;

        try
        {
            var chatPath = loadChat.WorkspaceId == Guid.Empty
                ? Path.Join(SettingsManager.DataDirectory, "tempChats", loadChat.ChatId.ToString())
                : Path.Join(SettingsManager.DataDirectory, "workspaces", loadChat.WorkspaceId.ToString(), loadChat.ChatId.ToString());

            if (!Directory.Exists(chatPath))
                return null;

            var chatData = await File.ReadAllTextAsync(Path.Join(chatPath, "thread.json"), Encoding.UTF8);
            return JsonSerializer.Deserialize<ChatThread>(chatData, JSON_OPTIONS);
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            semaphore.Release();
        }
    }
    
    public static async Task<string> LoadWorkspaceNameAsync(Guid workspaceId)
    {
        if (workspaceId == Guid.Empty)
            return string.Empty;

        await WORKSPACE_TREE_CACHE_SEMAPHORE.WaitAsync();
        try
        {
            await EnsureTreeShellLoadedCoreAsync();
            if (WORKSPACE_TREE_CACHE.Workspaces.TryGetValue(workspaceId, out var cachedWorkspace) && !string.IsNullOrWhiteSpace(cachedWorkspace.WorkspaceName))
                return cachedWorkspace.WorkspaceName;

            // Not in cache — read from disk and update cache in the same semaphore scope
            // to avoid a second semaphore acquisition via UpdateWorkspaceNameInCacheAsync:
            var workspacePath = Path.Join(WorkspaceRootDirectory, workspaceId.ToString());
            var workspaceNamePath = Path.Join(workspacePath, "name");
            string workspaceName;

            try
            {
                if (!File.Exists(workspaceNamePath))
                {
                    workspaceName = TB("Unnamed workspace");
                    Directory.CreateDirectory(workspacePath);
                    await File.WriteAllTextAsync(workspaceNamePath, workspaceName, Encoding.UTF8);
                }
                else
                {
                    workspaceName = await File.ReadAllTextAsync(workspaceNamePath, Encoding.UTF8);
                    if (string.IsNullOrWhiteSpace(workspaceName))
                    {
                        workspaceName = TB("Unnamed workspace");
                        await File.WriteAllTextAsync(workspaceNamePath, workspaceName, Encoding.UTF8);
                    }
                }
            }
            catch
            {
                workspaceName = TB("Unnamed workspace");
            }

            // Update the cache directly (we already hold the semaphore):
            if (WORKSPACE_TREE_CACHE.Workspaces.TryGetValue(workspaceId, out var workspace))
                workspace.WorkspaceName = workspaceName;

            return workspaceName;
        }
        finally
        {
            WORKSPACE_TREE_CACHE_SEMAPHORE.Release();
        }
    }
    
    /// <summary>Deletes the given chat, asking the user to confirm that beforehand.</summary>
    /// <param name="dialogService">Used to show the confirmation.</param>
    /// <param name="workspaceId">Workspace that owns the chat; an empty id means a temporary chat.</param>
    /// <param name="chatId">Chat to delete.</param>
    /// <param name="askForConfirmation">False skips the question. Only for callers who already asked.</param>
    /// <returns>True when the chat is gone, which includes it never having been there. False when it is still there.</returns>
    /// <remarks>
    /// This is the one place that asks whether a chat may be deleted, because a deleted chat cannot
    /// be restored: there is no trash. Callers who do more than deleting have to honor the return
    /// value, or a declined question would still take the rest of their work with it.
    /// </remarks>
    public static async Task<bool> DeleteChatAsync(IDialogService dialogService, Guid workspaceId, Guid chatId, bool askForConfirmation = true)
    {
        var chat = await LoadChatAsync(new(workspaceId, chatId));
        
        // There is nothing left to delete, so the caller may go on:
        if (chat is null)
            return true;

        if (askForConfirmation && !await AskToDeleteChatAsync(dialogService, chat))
            return false;

        return await DeleteChatWithoutAskingAsync(workspaceId, chatId);
    }

    /// <summary>
    /// Asks the user whether to delete the given chat.
    /// </summary>
    /// <remarks>
    /// The one place which words this question, also for a new chat which lives in memory only, see ChatsInMemory.
    /// </remarks>
    /// <param name="dialogService">Used to ask.</param>
    /// <param name="chat">The chat to delete.</param>
    /// <returns>True when the user agreed.</returns>
    public static async Task<bool> AskToDeleteChatAsync(IDialogService dialogService, ChatThread chat)
    {
        var workspaceName = await LoadWorkspaceNameAsync(chat.WorkspaceId);
        var dialogParameters = new DialogParameters<ConfirmDialog>
        {
            {
                x => x.Message, (chat.WorkspaceId == Guid.Empty) switch
                {
                    true => string.Format(TA("Are you sure you want to delete the chat '{0}'?"), chat.Name),
                    false => string.Format(TA("Are you sure you want to delete the chat '{0}' in the workspace '{1}'?"), chat.Name, workspaceName),
                }
            },
        };

        var dialogReference = await dialogService.ShowAsync<ConfirmDialog>(TB("Delete Chat"), dialogParameters, Dialogs.DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        return dialogResult is { Canceled: false };
    }

    /// <summary>
    /// Asks the user for a new name of a chat.
    /// </summary>
    /// <remarks>
    /// The one place which words this question, for the menu of a chat in the list and for the menu
    /// beside the name of the open chat alike.
    /// </remarks>
    /// <param name="dialogService">Used to ask.</param>
    /// <param name="chatName">The name the chat has now, which the field starts with.</param>
    /// <returns>The new name, or null when the user canceled.</returns>
    public static async Task<string?> AskForChatNameAsync(IDialogService dialogService, string chatName)
    {
        var dialogParameters = new DialogParameters<SingleInputDialog>
        {
            { x => x.Message, string.Format(TA("Please enter a new or edit the name for your chat '{0}':"), chatName) },
            { x => x.InputHeaderText, TB("Chat Name") },
            { x => x.UserInput, chatName },
            { x => x.ConfirmText, TB("Rename") },
            { x => x.ConfirmColor, Color.Info },
            { x => x.AllowEmptyInput, false },
            { x => x.EmptyInputErrorMessage, TA("Please enter a chat name.") },
        };

        var dialogReference = await dialogService.ShowAsync<SingleInputDialog>(TB("Rename Chat"), dialogParameters, Dialogs.DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        return dialogResult is { Canceled: false, Data: string name } ? name : null;
    }

    /// <summary>
    /// Deletes the given chat without asking, together with what it received.
    /// </summary>
    /// <param name="workspaceId">Workspace that owns the chat; an empty id means a temporary chat.</param>
    /// <param name="chatId">Chat to delete.</param>
    /// <returns>True when the chat is gone, which includes it never having been there. False when another operation holds it.</returns>
    /// <remarks>
    /// The way every chat leaves the disk: the one the user deletes, see DeleteChatAsync, and the
    /// temporary one which the maintenance deletes, see TemporaryChatService. What a chat received,
    /// e.g., the documents and web pages in the provenance store, goes along right away, so that it
    /// does not outlive the chat until the next start. A chat which is still open and gets stored
    /// again afterward comes back without it.
    /// </remarks>
    internal static async Task<bool> DeleteChatWithoutAskingAsync(Guid workspaceId, Guid chatId)
    {
        if (!await DeleteChatDirectoryAsync(workspaceId, chatId, beforeDeleting: null))
            return false;

        // What the chat received goes with it:
        await ChatProvenance.ForgetChatsAsync([chatId]);
        return true;
    }

    /// <summary>
    /// Takes a chat off the disk while it lives on in memory, because it moves into a place which never stores its chats.
    /// </summary>
    /// <remarks>
    /// Unlike deleting the chat, this keeps what the chat received, since the chat is still there. The
    /// transcripts of the message being written lie in the directory of the chat, and go back into the
    /// staging area, from where storing the chat again would take them. A transcript of a sent message
    /// would go with the directory, but only a new chat moves this way, and it has sent nothing yet.
    /// </remarks>
    /// <param name="chat">The chat, which still names the place it is stored in.</param>
    /// <returns>True when the chat is off the disk, which includes it never having been there. False when another operation holds it.</returns>
    internal static Task<bool> TakeChatOffDiskAsync(ChatThread chat)
    {
        var chatDirectory = GetChatDirectory(chat.WorkspaceId, chat.ChatId);
        return DeleteChatDirectoryAsync(chat.WorkspaceId, chat.ChatId, beforeDeleting: () => chat.Draft.ReplaceAttachments(attachment =>
            attachment is ManagedTranscriptAttachment { IsStaged: false } transcript && PathTools.IsInsideDirectory(chatDirectory, transcript.FilePath) && File.Exists(transcript.FilePath)
                ? ManagedTranscriptAttachment.StageAgain(transcript)
                : attachment));
    }

    /// <summary>
    /// Deletes the directory of a chat, while holding the chat, and removes the chat from the cache.
    /// </summary>
    /// <param name="workspaceId">Workspace that owns the chat; an empty id means a temporary chat.</param>
    /// <param name="chatId">Chat whose directory goes.</param>
    /// <param name="beforeDeleting">What has to happen while the chat is held, before its directory goes, or null.</param>
    /// <returns>True when the directory is gone, which includes it never having been there. False when another operation holds the chat.</returns>
    private static async Task<bool> DeleteChatDirectoryAsync(Guid workspaceId, Guid chatId, Action? beforeDeleting)
    {
        var chatDirectory = GetChatDirectory(workspaceId, chatId);
        var (acquired, semaphore) = await TryAcquireChatSemaphoreAsync(workspaceId, chatId, nameof(DeleteChatDirectoryAsync));

        // Another operation holds the chat, so it stays where it is:
        if (!acquired)
            return false;

        try
        {
            beforeDeleting?.Invoke();
            if (Directory.Exists(chatDirectory))
                Directory.Delete(chatDirectory, true);

            await UpdateCacheAfterChatDeleted(workspaceId, chatId);
        }
        finally
        {
            semaphore.Release();
            ForgetChatSemaphore(workspaceId, chatId);
        }

        return true;
    }

    /// <summary>
    /// Deletes the given workspace together with all of its chats, unless one of them is busy.
    /// </summary>
    /// <param name="workspaceId">The workspace to delete.</param>
    /// <param name="isChatBusy">Whether an answer or a transcript is being made for the chat with the given ID.</param>
    /// <returns>True when the workspace is gone, which includes it never having been there. False when a busy chat kept it.</returns>
    /// <remarks>
    /// The work on a busy chat stores the chat once more when it is done. That would create the
    /// directory of the chat anew and the one of the workspace with it, which then comes back as an
    /// unnamed workspace. Deleting all chats but the busy one would be no better: the user asked for
    /// the workspace to go, not for some of its chats. Hence, a busy chat keeps the whole workspace.<br/><br/>
    ///
    /// Asking the user beforehand is up to the caller, and so is taking an open chat of the workspace
    /// off the screen.
    /// </remarks>
    public static async Task<bool> DeleteWorkspaceAsync(Guid workspaceId, Func<Guid, bool> isChatBusy)
    {
        var chatIds = ReadChatIdsOfWorkspace(workspaceId);
        if (chatIds.Any(isChatBusy))
            return false;

        var workspacePath = Path.Join(WorkspaceRootDirectory, workspaceId.ToString());
        if (Directory.Exists(workspacePath))
            Directory.Delete(workspacePath, true);

        await RemoveWorkspaceFromCacheAsync(workspaceId);
        foreach (var chatId in chatIds)
            ForgetChatSemaphore(workspaceId, chatId);

        // What its chats received goes with them:
        await ChatProvenance.ForgetChatsAsync(chatIds);
        return true;
    }

    /// <summary>
    /// Ensures that a workspace with the given identity exists on disk and in the cache.
    /// An existing workspace keeps its current name.
    /// </summary>
    public static async Task EnsureWorkspace(Guid workspaceId, string workspaceName)
    {
        var workspacePath = Path.Join(WorkspaceRootDirectory, workspaceId.ToString());
        var workspaceNamePath = Path.Join(workspacePath, "name");
        
        if (!Path.Exists(workspacePath))
            Directory.CreateDirectory(workspacePath);
        
        try
        {
            if (!File.Exists(workspaceNamePath))
            {
                await File.WriteAllTextAsync(workspaceNamePath, workspaceName, Encoding.UTF8);
            }
            else
            {
                var existing = await File.ReadAllTextAsync(workspaceNamePath, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(existing))
                    await File.WriteAllTextAsync(workspaceNamePath, workspaceName, Encoding.UTF8);
            }
        }
        catch
        {
            // Ignore IO issues to avoid interrupting background initialization.
        }

        await AddWorkspaceToCacheAsync(workspaceId, workspacePath, workspaceName);
    }

    public static async Task EnsureBiasWorkspace() => await EnsureWorkspace(KnownWorkspaces.BIAS_WORKSPACE_ID, "Bias of the Day");

    public static async Task EnsureERIServerWorkspace() => await EnsureWorkspace(KnownWorkspaces.ERI_SERVER_WORKSPACE_ID, "ERI Servers");
}
