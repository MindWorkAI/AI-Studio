using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json.Serialization;

using AIStudio.Chat.Charts;
using AIStudio.Components;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Security;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;
using AIStudio.Tools.ERIClient.DataModel;
using AIStudio.Tools.Web;

namespace AIStudio.Chat;

/// <summary>
/// Data structure for a chat thread.
/// </summary>
public sealed record ChatThread
{
    private static readonly ILogger<ChatThread> LOGGER = Program.LOGGER_FACTORY.CreateLogger<ChatThread>();
    
    /// <summary>
    /// The unique identifier of the chat thread.
    /// </summary>
    public Guid ChatId { get; set; }
    
    /// <summary>
    /// The unique identifier of the workspace.
    /// </summary>
    public Guid WorkspaceId { get; set; }

    /// <summary>
    /// The monotonically increasing number used for managed media transcript filenames.
    /// </summary>
    public ulong LastMediaTranscriptNumber { get; set; }

    /// <summary>
    /// The monotonically increasing number used for the filenames of the documents the AI loaded from the web.
    /// </summary>
    public ulong LastWebDocumentNumber { get; set; }

    /// <summary>
    /// The highest number a calculation result of this chat ever had, also after the result is gone.
    /// </summary>
    /// <remarks>
    /// An ID which a message names must never lead to another result, so no number is used twice. The number of the next
    /// result follows from more than this counter, see ChatCalculationResults: a copy of this thread made with a with
    /// expression, which is still the same chat, counts on its own.
    /// </remarks>
    public ulong LastCalculationResultNumber { get; set; }

    /// <summary>
    /// The calculation results which outlive their answers, since a summary took the place of these answers.
    /// </summary>
    /// <remarks>
    /// They stay for as long as the chat does. Replaced as a whole rather than changed, since the chat may be stored meanwhile.
    /// </remarks>
    public List<StoredCalculationResult> KeptCalculationResults { get; set; } = [];

    /// <summary>
    /// The message the user is writing in this chat and has not sent yet.
    /// </summary>
    /// <remarks>
    /// Every copy of this thread made with a with expression shares the draft, because such a copy is
    /// still the same chat. A copy which becomes another chat needs a draft of its own.
    /// </remarks>
    public ChatDraft Draft { get; set; } = new();

    // Compatibility shim: until v26.9.1, a chat stored only the transcripts of its draft, in a list of their own. See documentation/compatibility-shims/2026-10-chat-pending-media-transcripts.md; remove after 2027-04-11.
    [JsonInclude]
    [JsonPropertyName("pending_media_transcripts")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal List<ManagedTranscriptAttachment>? LegacyPendingMediaTranscripts
    {
        get => null;
        set
        {
            if (value is not null)
                this.Draft.AddAttachments(value);
        }
    }

    /// <summary>
    /// Specifies the provider selected for the chat thread.
    /// </summary>
    public string SelectedProvider { get; set; } = string.Empty;

    /// <summary>
    /// Specifies the profile selected for the chat thread.
    /// </summary>
    public string SelectedProfile { get; set; } = string.Empty;
    
    /// <summary>
    /// Specifies the profile selected for the chat thread.
    /// </summary>
    public string SelectedChatTemplate { get; set; } = string.Empty;

    /// <summary>
    /// Specifies the tools selected for the chat thread, as the user chose them.
    /// </summary>
    /// <remarks>
    /// Null means the thread never stored a selection, which is the case for every chat written
    /// before tools existed: those open with the defaults of their component. An empty set is the
    /// opposite statement — the user switched every tool off and wants it to stay that way.<br/><br/>
    /// This is the unfiltered selection. What a provider may actually run is decided per request,
    /// because a provider with too little confidence must not cost the user a tool permanently.
    /// </remarks>
    public HashSet<string>? SelectedToolIds { get; set; }

    /// <summary>
    /// Indicates whether to include the current date and time in the system prompt.
    /// False by default for backward compatibility.
    /// </summary>
    public bool IncludeDateTime { get; set; } = false;

    /// <summary>
    /// The data source options for this chat thread.
    /// </summary>
    public DataSourceOptions DataSourceOptions { get; set; } = new();

    /// <summary>
    /// The folders the user chose for this chat, each with what the AI may do there, in the order they were chosen.
    /// </summary>
    /// <remarks>
    /// The Files tools read in all of them, and the tools which write files write into those the user opened for it, see
    /// ChatFolderAccess. Depending on the settings of the tools, they count in addition to the home folder of the user,
    /// or instead of it. The paths lead to folders of the user, so they stay absolute. A folder which
    /// no longer exists, or which the exclusion list of the tool leaves out, stays here and is skipped
    /// by every search, so that it counts again once it is back or no longer excluded. The model never
    /// sees these paths, only the label of each folder, see FileSearchRoots.
    /// </remarks>
    public List<ChatFolder> Folders { get; set; } = [];

    /// <summary>
    /// The AI-selected data sources for this chat thread.
    /// </summary>
    [JsonConverter(typeof(AISelectedDataSourcesConverter))]
    public IReadOnlyList<DataSourceAISelected> AISelectedDataSources { get; set; } = [];

    /// <summary>
    /// The augmented data for this chat thread. Will be inserted into the system prompt.
    /// </summary>
    /// <remarks>
    /// Not stored: it belongs to one request. The classic RAG process empties and writes it anew for
    /// every message, a regenerated answer included, and a rollback empties it, so nothing reads it
    /// once the answer is there. What the AI read of it is kept with the answer instead, as the
    /// passages of its sources, see ContentText.StoreReceivedContentAsync. Stored, it was often the
    /// largest part of a chat file. Older chat files still hold it; it is ignored on loading and
    /// left out on their next save.
    /// </remarks>
    [JsonIgnore]
    public string AugmentedData { get; set; } = string.Empty;

    /// <summary>
    /// The data security to use, derived from the data sources used so far.
    /// </summary>
    public DataSourceSecurity DataSecurity { get; set; } = DataSourceSecurity.NOT_SPECIFIED;

    /// <summary>
    /// The minimum confidence required for providers that continue this chat. It is raised whenever
    /// a tool returned sensitive data, and whenever a data source was used which demands a higher
    /// level. Both cases share one rule: once such data is in the thread, every provider which
    /// continues it must meet the level.
    /// </summary>
    [JsonInclude]
    public ConfidenceLevel RequiredProviderConfidence { get; internal set; } = ConfidenceLevel.NONE;

    public void RequireProviderConfidence(ConfidenceLevel minimumProviderConfidence)
    {
        if (minimumProviderConfidence > this.RequiredProviderConfidence)
            this.RequiredProviderConfidence = minimumProviderConfidence;
    }

    /// <summary>
    /// Tightens the data security of this chat to what the data brought in demands, and never
    /// loosens it.
    /// </summary>
    /// <remarks>
    /// Data which may only be used with self-hosted providers keeps the chat restricted to them,
    /// no matter what comes in later: the data was seen by this chat. Data which may be used with
    /// any provider marks the chat as one which holds data of a data source, while a restriction set
    /// earlier stays. NOT_SPECIFIED demands nothing and changes nothing.<br/><br/>
    /// Shared by the RAG process and by tools which search the data sources, so both tighten a chat
    /// the same way. The rule itself is DataSourceSecurityExtensions.TightenedBy, which
    /// ChatRestrictions uses as well for content which leaves the chat.
    /// </remarks>
    /// <param name="dataSecurity">What the data brought in demands.</param>
    public void RequireDataSecurity(DataSourceSecurity dataSecurity) => this.DataSecurity = this.DataSecurity.TightenedBy(dataSecurity);

    /// <summary>
    /// Where this chat may still send data, because of the internal content it holds: mails, a
    /// search of the wiki, an internal web page, or passages of a data source.
    /// </summary>
    /// <remarks>
    /// The third thing the thread ratchets, next to the data security and the required provider
    /// confidence: once internal content is in the thread, every tool which runs afterwards could
    /// carry it out, in a search query or in the address of a web page. It only ever gets stricter,
    /// and a later change of the settings of a mailbox, a data source, or Read Web Page does not
    /// loosen it either, because the content was read under the old one. A chat which holds no
    /// internal content demands nothing.
    /// </remarks>
    [JsonInclude]
    public OutboundDataRequirement RequiredOutboundDataRestriction { get; internal set; } = OutboundDataRequirement.NONE;

    /// <summary>
    /// Tightens where this chat may still send data to what the data brought in demands, and
    /// never loosens it.
    /// </summary>
    /// <param name="requirement">What the data brought in demands.</param>
    public void RequireOutboundDataRestriction(OutboundDataRequirement requirement) => this.RequiredOutboundDataRestriction = this.RequiredOutboundDataRestriction.StricterOf(requirement);

    /// <summary>
    /// Tightens this chat to everything another thread demands, because what that thread read comes
    /// along with its result.
    /// </summary>
    /// <remarks>
    /// For an assistant which lets tools work in a thread of its own and carries the result over into
    /// the thread it shows: without this, the result would arrive without the restrictions its data
    /// demands, and a chat started from it could hand that data to any provider or tool. All three
    /// ratchets go along, and so do the web addresses its models wrote; each part only tightens.
    /// </remarks>
    /// <param name="otherThread">The thread whose result this chat takes over.</param>
    public void RequireRestrictionsOf(ChatThread otherThread) => this.RequireRestrictions(otherThread.CaptureRestrictions());

    /// <summary>
    /// What this chat demands of everybody who continues with its content, as it stands right now.
    /// </summary>
    /// <remarks>
    /// A snapshot for content which leaves this chat, such as a message sent to an assistant: the chat
    /// may tighten later on, while an answer is still being written, but the content which left does
    /// not hold what arrives afterward. A method rather than a property, so that the snapshot is not
    /// stored along with the chat.
    /// </remarks>
    /// <returns>The restrictions of this chat.</returns>
    public ChatRestrictions CaptureRestrictions() => new(this.RequiredProviderConfidence, this.DataSecurity, this.RequiredOutboundDataRestriction, this.WebAddressesWrittenByModels);

    /// <summary>
    /// Tightens this chat to everything the given restrictions demand, and never loosens it.
    /// </summary>
    /// <remarks>
    /// For content which arrives with the restrictions of where it was written, see CaptureRestrictions.
    /// Each part tightens on its own, by the same rules as when this chat reads something itself.
    /// </remarks>
    /// <param name="restrictions">What the content arriving demands.</param>
    public void RequireRestrictions(ChatRestrictions restrictions)
    {
        this.RequireProviderConfidence(restrictions.ProviderConfidence);
        this.RequireDataSecurity(restrictions.DataSecurity);
        this.RequireOutboundDataRestriction(restrictions.OutboundData);
        this.WebAddressesWrittenByModels = this.WebAddressesWrittenByModels.Union(restrictions.WebAddressesWrittenByModels);
    }

    /// <summary>
    /// The web addresses a model wrote which reached this chat inside a message of the user, as request
    /// keys, see WebAddresses.CreateRequestKey.
    /// </summary>
    /// <remarks>
    /// An answer of a model which is sent on, to an assistant or into a new chat, becomes a message of the
    /// user there. Its addresses would then pass for ones the user gave, see IsWebAddressGivenToTheModel,
    /// although a model chose them and could have put anything of the chat it came from into them. This
    /// set keeps them apart, see ChatRestrictions.WithWebAddressesWrittenByModelIn.<br/><br/>
    ///
    /// Stored with the chat, unlike the other sets of addresses: forgetting it after a restart would let
    /// the chat know more addresses, not fewer. It only ever grows, like the other restrictions, and it is
    /// immutable, so that a copy of the thread never shares a set which grows later.
    /// </remarks>
    [JsonInclude]
    public ImmutableHashSet<string> WebAddressesWrittenByModels { get; internal set; } = [];

    /// <summary>
    /// The name of the chat thread. Usually generated by an AI model or manually edited by the user.
    /// </summary>
    public string Name { get; set; } = string.Empty;
    
    /// <summary>
    /// The current system prompt for the chat thread.
    /// </summary>
    public string SystemPrompt { get; set; } = string.Empty;

    /// <summary>
    /// Which assistant chose the system prompt of this chat, and how; null when the chat got its prompt elsewhere.
    /// </summary>
    /// <remarks>
    /// Set when a chat continues the conversation of an assistant, see AssistantBase.ChatSystemPrompt, so that
    /// the dialog showing the system prompt names the assistant rather than calling it the prompt of this chat.
    /// </remarks>
    public ChatSystemPromptOrigin? SystemPromptOrigin { get; set; }

    /// <summary>
    /// The content blocks of the chat thread.
    /// </summary>
    public List<ContentBlock> Blocks { get; set; } = [];

    /// <summary>
    /// The component running this thread, which decides the tools it may use and what its requests name.
    /// </summary>
    /// <remarks>
    /// None until somebody sets it: whoever sends a thread states which component they are. A place
    /// which forgets that shows up as a request without a component, instead of silently counting as chat.
    /// </remarks>
    [JsonIgnore]
    public AIStudio.Tools.Components RuntimeComponent { get; set; } = AIStudio.Tools.Components.NONE;

    /// <summary>
    /// The rules under which the model may call tools in this thread, or null for those of the chat, see ToolCallingPolicy.CHAT.
    /// </summary>
    [JsonIgnore]
    public ToolCallingPolicy? RuntimeToolCallingPolicy { get; set; }

    /// <summary>
    /// Who drives this thread and decides which single tools its model gets, such as the run of an agent, or null where the selection alone counts.
    /// </summary>
    [JsonIgnore]
    public IToolHarness? RuntimeToolHarness { get; set; }

    /// <summary>
    /// The name of the assistant plugin running this thread, or empty for any other component.
    /// </summary>
    [JsonIgnore]
    public string RuntimeAssistantName { get; set; } = string.Empty;

    [JsonIgnore]
    public HashSet<string> RuntimeSelectedToolIds { get; set; } = [];

    /// <summary>
    /// Whether somebody sees the answer of this thread while it is written, and can confirm a tool call there.
    /// </summary>
    /// <remarks>
    /// Set by the chat and by the assistants for the threads they show. A thread which nobody sees,
    /// such as one of the batch processing, keeps it false: a call which needs confirmation then
    /// runs only when its collection was allowed beforehand, see ApprovedToolCollectionIds,
    /// rather than waiting for an answer which never comes. See ToolApprovalRules.
    /// </remarks>
    [JsonIgnore]
    public bool RuntimeAsksForToolApproval { get; set; }

    /// <summary>
    /// Whether the visible messages of the user in this thread are what the user wrote, so that each one is the question
    /// about the images attached to it, see AttachedImageService.
    /// </summary>
    /// <remarks>
    /// Set by the chat and by the chats inside other pages. An assistant builds its prompts from its settings, and names a
    /// question of its own instead, see ContentText.RuntimeImageQuestion.
    /// </remarks>
    [JsonIgnore]
    public bool RuntimeUserMessagesAreQuestions { get; set; }

    /// <summary>
    /// Whether the model gets the images of this thread themselves, whatever the settings say.
    /// </summary>
    /// <remarks>
    /// Only for the AI operations which look at an image, see AIOperationBase: describing one would never end otherwise.
    /// Such a model has no tools and no conversation, and the filter against prompt injections checks what it writes.
    /// Never set this for a chat or an assistant: their images would reach the model unfiltered.
    /// </remarks>
    [JsonIgnore]
    public bool RuntimeImagesAreNative { get; internal set; }

    /// <summary>
    /// Whether somebody decided already what the model gets of the images of this thread, so that its requests take that
    /// over instead of asking AttachedImageService anew.
    /// </summary>
    /// <remarks>
    /// For an assistant which sends the same images with several requests, each in a thread of its own: it prepares the
    /// images once, so that a failure and a finding of the filter reach the user once. The result lies on the messages, see
    /// ContentText.RuntimePreparedImages; an image of a message without one never leaves AI Studio.
    /// </remarks>
    [JsonIgnore]
    public bool RuntimeImagesArePrepared { get; internal set; }

    /// <summary>
    /// Where the tools of this thread may write files, and how much, when the work behind it sets that itself, such as an
    /// agent; null for a chat, where the folders of the chat and the settings count.
    /// </summary>
    /// <remarks>
    /// Threads of the same work share one scope, and with it the budget, see FileWriteScope.
    /// </remarks>
    [JsonIgnore]
    public FileWriteScope? RuntimeFileWriteScope { get; set; }

    /// <summary>
    /// The tool collections the user allowed for the rest of this chat, so their calls run without asking.
    /// </summary>
    /// <remarks>
    /// Stored with the chat, so the allowance holds when the user comes back to the chat, also after a
    /// restart. Counts only while the organization permits such an allowance, and never for a tool which
    /// asks for every call, see ToolApprovalRules.MayApproveForWholeChat. A tool which asks in every mode is
    /// allowed for the chat by itself, see ApprovedToolIds, but an allowance given beforehand for work out of
    /// sight names its collection here all the same, see ToolRunConsentService.<br/><br/>
    /// A copy made with a with expression shares this set. That is right for a copy which stays the same
    /// chat, such as one with another profile, since an allowance given while an answer is written then
    /// reaches the chat. A copy which starts another chat gets a set of its own, see AssistantBase.SendToAssistant,
    /// and so does a hidden thread of a run, which holds only what the user allowed for that run, see
    /// BflThreadFactory.PrepareForRequest.
    /// </remarks>
    public HashSet<string> ApprovedToolCollectionIds { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The tools which ask in every mode and which the user allowed for the rest of this chat, each by itself.
    /// </summary>
    /// <remarks>
    /// Such a tool, see ToolApprovalRequirement.ALWAYS, does something nobody should allow by a setting alone, such as
    /// searching the computer of the user. Allowing it for the chat therefore allows that tool and no other one of its
    /// collection: whoever lets the AI find files has not let it read them. Stored, counted, and shared by copies like
    /// ApprovedToolCollectionIds, and a copy which starts another chat or a hidden thread of a run gets a set of its
    /// own as well.
    /// </remarks>
    public HashSet<string> ApprovedToolIds { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The tools the model loaded in this chat, in the order of loading, see ToolLoadingCalls.
    /// </summary>
    /// <remarks>
    /// Stored with the chat, so the model gets them right away with the next message instead of searching for them
    /// again. This is no permission: each request still offers only the tools which are selected and may run, and
    /// ignores the others.<br/><br/>
    /// Tools are only ever added, while the chat may be stored or its tokens counted, so the collection takes both at the
    /// same time. A copy made with a with expression shares it, as it shares the allowances above, and a copy which
    /// starts another chat gets a collection of its own.
    /// </remarks>
    public ConcurrentQueue<string> LoadedToolIds { get; set; } = [];

    /// <summary>
    /// Notes the tools the model loaded, so that it keeps them for the rest of the chat.
    /// </summary>
    /// <param name="toolIds">The IDs of the tools, in the order of loading.</param>
    public void RememberLoadedTools(IEnumerable<string> toolIds)
    {
        foreach (var toolId in toolIds.Where(toolId => !this.LoadedToolIds.Contains(toolId, StringComparer.Ordinal)))
            this.LoadedToolIds.Enqueue(toolId);
    }

    /// <summary>
    /// The web addresses tools returned in this chat since it was opened, as request keys, see
    /// WebAddresses.CreateRequestKey.
    /// </summary>
    /// <remarks>
    /// Addresses the model wrote into the call itself are left out, see ToolCallOutcome.ReturnedWebAddresses.
    /// Not stored: each answer stores those addresses its own tools returned which a later message
    /// still shows the model, see ContentText.WebAddressesFromTools, so they outlast a restart. This
    /// set covers the runs without an answer in the chat, such as those of the assistants, and the
    /// addresses no later message shows, such as the links of a page read. It is never emptied, so
    /// the addresses of an answer which was deleted or generated anew count until the chat is closed.
    /// </remarks>
    [JsonIgnore]
    public HashSet<string> RuntimeWebAddressesFromTools { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The web addresses in the system prompt the last request was sent with, as request keys.
    /// </summary>
    /// <remarks>
    /// Collected by PrepareSystemPrompt, because the system prompt is put together only then: from
    /// the chat template, the content of the data sources the RAG process found, the profile and
    /// the tool policy. Not stored, since every request puts it together anew.
    /// </remarks>
    [JsonIgnore]
    public IReadOnlySet<string> RuntimeSystemPromptWebAddresses { get; internal set; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// Whether a web address was given to the model rather than chosen by it.
    /// </summary>
    /// <remarks>
    /// Given means: it stands in the system prompt, see RuntimeSystemPromptWebAddresses, in a
    /// message of the user or a document attached to one, see ContentText.RuntimeAttachmentWebAddresses,
    /// or a tool returned it, see RuntimeWebAddressesFromTools and ContentText.WebAddressesFromTools
    /// of the answers in this chat. What the model wrote itself never
    /// counts, its answers included, because the model could have put anything of the chat into it.
    /// Neither does what any model wrote and what reached this chat as a message of the user, such
    /// as an answer sent here from another chat, see WebAddressesWrittenByModels. The comparison is
    /// the one of WebAddresses.CreateRequestKey, so an address counts when it asks the server for
    /// the same.<br/><br/>
    /// Shared by both rules of Read Web Page which depend on it: a free address choice switched
    /// off, and a mailbox which allows the addresses from the chat only.
    /// </remarks>
    /// <param name="url">The address the model wants to read.</param>
    /// <returns>True when the address was given to the model.</returns>
    public bool IsWebAddressGivenToTheModel(Uri url)
    {
        var requestKey = WebAddresses.CreateRequestKey(url);
        if (this.RuntimeWebAddressesFromTools.Contains(requestKey) || this.RuntimeSystemPromptWebAddresses.Contains(requestKey))
            return true;

        // A tool returned it for one of the answers, possibly before a restart:
        if (this.Blocks.Any(block => block.Role is ChatRole.AI && block.Content is ContentText answer && answer.WebAddressesFromTools.Contains(requestKey)))
            return true;

        var messagesOfTheUser = this.Blocks
            .Where(block => block.Role is ChatRole.USER)
            .Select(block => block.Content)
            .OfType<ContentText>()
            .ToList();

        if (messagesOfTheUser.Any(content => content.RuntimeAttachmentWebAddresses.Contains(requestKey)))
            return true;

        // A model wrote it, even though it stands in a message of the user:
        if (this.WebAddressesWrittenByModels.Contains(requestKey))
            return false;

        return messagesOfTheUser
            .SelectMany(content => WebAddresses.Find(content.Text))
            .Any(address => WebAddresses.TryCreateRequestKey(address, out var key) && string.Equals(key, requestKey, StringComparison.Ordinal));
    }

    /// <summary>
    /// Whether the tools of this run were named by the assistant's own rules instead of chosen by
    /// the user.
    /// </summary>
    /// <remarks>
    /// A user who cannot see a tool selection must not get tools they never picked, which is why
    /// running tools normally requires a visible selection. That rule misses the case where nobody
    /// asked the user in the first place: a document analysis policy or an assistant plugin names
    /// its tools, and hiding the selection is the point rather than an obstacle. This flag tells
    /// the providers which of the two they are looking at.
    /// </remarks>
    [JsonIgnore]
    public bool RuntimeToolsAreAssistantManaged { get; set; }

    /// <summary>
    /// Whether this thread may run tools at all.
    /// </summary>
    public bool MayRunTools(SettingsManager settingsManager) => this.RuntimeToolsAreAssistantManaged || settingsManager.IsToolSelectionVisible(this.RuntimeComponent);

    /// <summary>
    /// Whether a request of this thread goes through the tool calling loop instead of straight to the provider.
    /// </summary>
    /// <remarks>
    /// A caller which brings rules of its own relies on them also when the model has no tools, e.g., to be asked before
    /// each request, and only the loop knows them.
    /// </remarks>
    /// <param name="offer">The tools the model may call.</param>
    public bool NeedsToolCallingLoop(ToolOffer offer) => !offer.IsEmpty || this.RuntimeToolCallingPolicy is not null;
    
    /// <summary>
    /// Prepares the system prompt for the chat thread, and remembers what it was built from.
    /// </summary>
    /// <remarks>
    /// The actual system prompt depends on the selected profile. If no profile is selected,
    /// the system prompt is returned as is. When a profile is selected, the system prompt
    /// is extended with the profile chosen.
    /// </remarks>
    /// <param name="settingsManager">The settings manager instance to use.</param>
    /// <param name="runnableToolDefinitions">The tools which may run in this thread. Their instructions become part of the system prompt. Null when the thread runs without tools.</param>
    /// <returns>The prepared system prompt.</returns>
    public string PrepareSystemPrompt(SettingsManager settingsManager, IEnumerable<ToolDefinition>? runnableToolDefinitions = null)
    {
        var prepared = this.BuildSystemPrompt(settingsManager, runnableToolDefinitions);

        // We need a way to save the changed system prompt in our chat thread.
        // Otherwise, the chat thread will always tell us that it is using the
        // default system prompt:
        this.SystemPrompt = prepared.BasePrompt;
        LOGGER.LogInformation(prepared.Explanation);

        var systemPromptWebAddresses = new HashSet<string>(StringComparer.Ordinal);
        foreach (var address in WebAddresses.Find(prepared.Text))
            if (WebAddresses.TryCreateRequestKey(address, out var requestKey))
                systemPromptWebAddresses.Add(requestKey);

        this.RuntimeSystemPromptWebAddresses = systemPromptWebAddresses;

        return prepared.Text;
    }

    /// <summary>
    /// Works out the system prompt without changing anything about the thread.
    /// </summary>
    /// <remarks>
    /// Split off from the preparation above so that somebody can ask how long the next request
    /// would be. Counting the tokens of a conversation has to ask the same question the request
    /// asks -- a count against the prompt a person typed, rather than against the one a chat
    /// template, a data source, a profile and the tool policy make of it, is a number about a
    /// request which is never sent.
    ///
    /// Nothing here writes to the thread and nothing logs, because this runs while somebody types.
    ///
    /// Each part is recorded as it is added, in the order of the text, so that the dialog showing
    /// the prompt names the parts from the decisions made here rather than repeating them.
    /// </remarks>
    /// <param name="settingsManager">The settings manager instance to use.</param>
    /// <param name="runnableToolDefinitions">The tools which may run in this thread. Null when the thread runs without tools.</param>
    /// <returns>The system prompt and what building it decided.</returns>
    public PreparedSystemPrompt BuildSystemPrompt(SettingsManager settingsManager, IEnumerable<ToolDefinition>? runnableToolDefinitions = null)
    {
        var parts = new List<SystemPromptPart>();

        //
        // Use the information from the chat template, if provided. Otherwise, use the default system prompt
        //
        var chatTemplate = this.GetSelectedChatTemplate(settingsManager);
        var usesChatTemplate = chatTemplate != ChatTemplate.NO_CHAT_TEMPLATE;
        var allowProfile = !usesChatTemplate || chatTemplate.AllowProfileUsage;
        var systemPromptTextWithChatTemplate = usesChatTemplate ? chatTemplate.ToSystemPrompt() : this.SystemPrompt;
        var logMessage = usesChatTemplate
            ? $"Using chat template '{chatTemplate.Name}' for chat thread '{this.ChatId}'."
            : $"Using no chat template for chat thread '{this.ChatId}'.";

        parts.Add(usesChatTemplate
            ? new(SystemPromptPartKind.CHAT_TEMPLATE, systemPromptTextWithChatTemplate) { SourceName = chatTemplate.Name }
            : new(SystemPromptPartKind.BASE_PROMPT, systemPromptTextWithChatTemplate) { Origin = this.SystemPromptOrigin });

        //
        // Add augmented data, if available:
        //
        var isAugmentedDataAvailable = !string.IsNullOrWhiteSpace(this.AugmentedData);
        var systemPromptWithAugmentedData = isAugmentedDataAvailable switch
        {
            true => $"""
                     {systemPromptTextWithChatTemplate}

                     {this.AugmentedData}
                     """,

            false => systemPromptTextWithChatTemplate,
        };

        if (isAugmentedDataAvailable)
            parts.Add(new(SystemPromptPartKind.RETRIEVED_DATA, this.AugmentedData));

        logMessage = isAugmentedDataAvailable
            ? $"{logMessage} Augmented data is available for the chat thread."
            : $"{logMessage} No augmented data is available for the chat thread.";

        //
        // Add information from the profile if available and allowed. A selected profile which the
        // chat template does not allow is reported, so that nobody wonders where it went:
        //
        string systemPromptText;
        var profileNote = $"Using no profile for chat thread '{this.ChatId}'.";
        var profile = this.GetSelectedProfile(settingsManager);
        var switchedOffProfile = Profile.NO_PROFILE;
        if (profile == Profile.NO_PROFILE)
            systemPromptText = systemPromptWithAugmentedData;
        else if (!allowProfile)
        {
            systemPromptText = systemPromptWithAugmentedData;
            switchedOffProfile = profile;
        }
        else
        {
            var profilePrompt = profile.ToSystemPrompt();
            profileNote = $"Using profile '{profile.Name}' for chat thread '{this.ChatId}'.";
            systemPromptText = $"""
                                {systemPromptWithAugmentedData}

                                {profilePrompt}
                                """;

            parts.Add(new(SystemPromptPartKind.PROFILE, profilePrompt) { SourceName = profile.Name });
        }

        var instructedTools = ToolSelectionRules.GetInstructedTools(runnableToolDefinitions ?? []);
        var toolPolicy = ToolSelectionRules.BuildToolPolicyPrompt(instructedTools);
        if (!string.IsNullOrWhiteSpace(toolPolicy))
        {
            systemPromptText = $"""
                                {systemPromptText}

                                {toolPolicy}
                                """;

            parts.Add(new(SystemPromptPartKind.TOOL_INSTRUCTIONS, toolPolicy) { Tools = instructedTools });
        }

        //
        // Explain the notes in front of the earlier answers, see ToolCallHistoryNote. Also without
        // tools: the note then tells the model what it read, and this tells it that it no longer
        // has the content.
        //
        if (ToolCallHistoryNote.IsInAnyOf(this.Blocks))
        {
            systemPromptText = $"""
                                {systemPromptText}

                                {ToolCallHistoryNote.SYSTEM_PROMPT_EXPLANATION}
                                """;

            parts.Add(new(SystemPromptPartKind.HISTORY_NOTES, ToolCallHistoryNote.SYSTEM_PROMPT_EXPLANATION));
        }

        var explanation = $"{logMessage} {profileNote}";
        if(!this.IncludeDateTime)
            return new(systemPromptText, systemPromptTextWithChatTemplate, explanation, parts, switchedOffProfile);

        //
        // Prepend the current date and time to the system prompt:
        //
        var nowUtc = DateTime.UtcNow;
        var nowLocal = DateTime.Now;
        var currentDateTime = string.Create(
            new CultureInfo("en-US"),
            $"Today is {nowUtc:dddd, MMMM d, yyyy h:mm tt} (UTC) and {nowLocal:dddd, MMMM d, yyyy h:mm tt} (local time)."
        );

        var withDateTime = $"""
                            {currentDateTime}

                            {systemPromptText}
                            """;

        parts.Insert(0, new(SystemPromptPartKind.DATE_TIME, currentDateTime));
        return new(withDateTime, systemPromptTextWithChatTemplate, explanation, parts, switchedOffProfile);
    }

    /// <summary>
    /// The chat template selected for this thread, or ChatTemplate.NO_CHAT_TEMPLATE when there is none.
    /// </summary>
    /// <remarks>
    /// A selection which is no ID, the ID of no chat template, or that of a chat template which no
    /// longer exists counts as none, so the thread falls back to its own system prompt.
    /// </remarks>
    /// <param name="settingsManager">The settings manager instance to use.</param>
    /// <returns>The selected chat template, or ChatTemplate.NO_CHAT_TEMPLATE.</returns>
    private ChatTemplate GetSelectedChatTemplate(SettingsManager settingsManager)
    {
        if (string.IsNullOrWhiteSpace(this.SelectedChatTemplate) || !Guid.TryParse(this.SelectedChatTemplate, out var chatTemplateId))
            return ChatTemplate.NO_CHAT_TEMPLATE;

        if (this.SelectedChatTemplate == ChatTemplate.NO_CHAT_TEMPLATE.Id || chatTemplateId == Guid.Empty)
            return ChatTemplate.NO_CHAT_TEMPLATE;

        return settingsManager.GetChatTemplateById(this.SelectedChatTemplate);
    }

    /// <summary>
    /// The profile selected for this thread, or Profile.NO_PROFILE when there is none.
    /// </summary>
    /// <remarks>
    /// The same rules as for the chat template: a selection which is no ID, the ID of no profile, or
    /// that of a profile which no longer exists counts as none. Whether the chat template lets the
    /// profile take part is decided by BuildSystemPrompt.
    /// </remarks>
    /// <param name="settingsManager">The settings manager instance to use.</param>
    /// <returns>The selected profile, or Profile.NO_PROFILE.</returns>
    private Profile GetSelectedProfile(SettingsManager settingsManager)
    {
        if (string.IsNullOrWhiteSpace(this.SelectedProfile) || !Guid.TryParse(this.SelectedProfile, out var profileId))
            return Profile.NO_PROFILE;

        if (this.SelectedProfile == Profile.NO_PROFILE.Id || profileId == Guid.Empty)
            return Profile.NO_PROFILE;

        return settingsManager.GetProfileById(this.SelectedProfile);
    }

    /// <summary>
    /// Removes a content block from this chat thread.
    /// </summary>
    /// <param name="content">The content block to remove.</param>
    /// <param name="removeForRegenerate">Indicates whether the content block is removed for
    /// regeneration purposes. True, when the content block is removed for regeneration purposes,
    /// which will not remove the previous user block if it is hidden from the user.</param>
    public void Remove(IContent content, bool removeForRegenerate = false)
    {
        var block = this.Blocks.FirstOrDefault(x => x.Content == content);
        if(block is null)
            return;

        //
        // Remove the previous user block if it is hidden from the user. Otherwise,
        // the experience might be confusing for the user.
        //
        // Explanation, using the ERI assistant as an example:
        // - The ERI assistant generates for every file a hidden user prompt.
        // - In the UI, the user can only see the AI's responses, not the hidden user prompts.
        // - Now, the user removes one AI response
        // - The hidden user prompt is still there, but the user can't see it.
        // - Since the user prompt is hidden, neither is it possible to remove nor edit it.
        // - This method solves this issue by removing the hidden user prompt when the AI response is removed.
        //
        if (block.Role is ChatRole.AI && !removeForRegenerate)
        {
            var sortedBlocks = this.Blocks.OrderBy(x => x.Time).ToList();
            var index = sortedBlocks.IndexOf(block);
            if (index > 0)
            {
                var previousBlock = sortedBlocks[index - 1];
                if (previousBlock.Role is ChatRole.USER && previousBlock.HideFromUser)
                {
                    this.DeleteManagedAttachments(previousBlock);
                    this.Blocks.Remove(previousBlock);
                }
            }
        }

        this.DeleteManagedAttachments(block);

        // Remove the block from the chat thread:
        this.Blocks.Remove(block);
    }

    /// <summary>
    /// Removes a user message whose text and attachments went back into the composer for editing.
    /// </summary>
    /// <remarks>
    /// Unlike Remove, this keeps the files of the managed attachments, such as transcripts. The composer
    /// still carries them, so deleting the files would leave the edited message pointing at nothing, and
    /// the user would have to transcribe the media all over again.<br/><br/>
    ///
    /// A managed attachment always belongs to exactly one owner: to a sent message, or to the draft in the
    /// composer, which this thread keeps in Draft. Sending hands the attachments of the draft to the
    /// new message; editing is the way back, so the message becomes the draft again. From then on, the
    /// rules of the draft apply: removing the attachment from the composer deletes its file, and
    /// opening the chat again brings it back into the composer.
    /// </remarks>
    /// <param name="content">The content of the user message to edit.</param>
    public void RemoveForEditing(IContent content)
    {
        var block = this.Blocks.FirstOrDefault(x => x.Content == content);
        if (block is null)
            return;

        if (block.Content is ContentText textContent)
            this.Draft.RestoreFromMessage(textContent);

        this.Blocks.Remove(block);
    }

    /// <summary>
    /// Stores the documents attached to the messages of this chat which were never sent, so that each
    /// one is read from the disk once.
    /// </summary>
    /// <remarks>
    /// Called before every request of the chat, see AIJobService. The request then sends the stored
    /// texts, see ContentText.PrepareTextContentForAI, and so does every later one. Assistants do not
    /// call this: their messages are made anew with every run, so every run would store its documents
    /// once more.<br/><br/>
    ///
    /// Nothing here may stop the request. A document which is not stored, e.g., since the store is not
    /// available, is read when the message is built, as every request did before.
    /// </remarks>
    /// <param name="readChangedAgain">Whether documents whose files changed since they were stored are read again, see DataChat.ReadChangedAttachmentsAgain.</param>
    /// <param name="within">The action the request belongs to, which reports what the filter removed; null when storing is one of its own.</param>
    public async Task StoreAttachedDocumentsAsync(bool readChangedAgain, PromptInjectionReportingScope? within = null)
    {
        var messages = this.Blocks.Select(block => block.Content).OfType<ContentText>().Where(text => text.HasDocumentsToStore(readChangedAgain)).ToList();
        if (messages.Count is 0)
            return;

        try
        {
            if (await ChatProvenance.GetStoreAsync() is not { } store)
                return;

            // One report for everything filtered out of the documents, as for the request itself:
            await using var reportingScope = Program.SERVICE_PROVIDER.GetRequiredService<PromptInjectionGuardService>().BeginAction(within);
            foreach (var message in messages)
                await message.StoreAttachedDocumentsAsync(store, this.ChatId, Program.RUST_SERVICE, reportingScope, readChangedAgain);
        }
        catch (Exception exception)
        {
            LOGGER.LogError(exception, "Failed to store the attached documents of the chat '{ChatId}'. They are read from the disk with every request.", this.ChatId);
        }
    }

    /// <summary>
    /// Rolls this chat thread back, so that the given content becomes the last block of the conversation.
    /// </summary>
    /// <remarks>
    /// Every later block is removed in conversation order, which is the order of the time stamps and
    /// the order in which the chat shows the blocks. That includes the blocks hidden from the user,
    /// such as the prompts an assistant sends into a chat: the user can neither see nor remove them,
    /// so leaving them behind would continue the chat with messages nobody knows about. Hidden blocks
    /// before the content stay, e.g. the example conversation of a chat template. The managed
    /// attachments of the removed blocks, such as transcripts, are deleted with them.<br/><br/>
    ///
    /// The augmented data and the AI-selected data sources are reset, too. Both describe the last
    /// retrieval, not a certain message, so after a rollback nobody knows whether they belong to a
    /// kept or to a removed one. The next message with active data sources retrieves anew; without
    /// active data sources, the chat continues without this context. The data source options stay,
    /// because they are the user's choice rather than the result of a message.<br/><br/>
    ///
    /// What stays as well is everything the thread ratchets for security reasons, namely the data
    /// security, the required provider confidence, and where the chat may still send data. They only
    /// ever tighten, because the data which raised them was seen by this thread. Removing the message that brought it in does not unsee
    /// it, so the chat keeps demanding the same of every provider which continues it.
    /// </remarks>
    /// <param name="content">The content to keep as the last block.</param>
    /// <returns>True when one or more later blocks were removed. False when the content is unknown or already the last block; the thread stays unchanged then.</returns>
    public bool RollBackTo(IContent content)
    {
        var sortedBlocks = this.Blocks.OrderBy(x => x.Time).ToList();
        var blockIndex = sortedBlocks.FindIndex(block => ReferenceEquals(block.Content, content));
        if (blockIndex < 0 || blockIndex == sortedBlocks.Count - 1)
            return false;

        foreach (var block in sortedBlocks.Skip(blockIndex + 1))
        {
            this.DeleteManagedAttachments(block);
            this.Blocks.Remove(block);
        }

        this.AugmentedData = string.Empty;
        this.AISelectedDataSources = [];
        return true;
    }

    /// <summary>
    /// Replaces every attachment of the chat, in its messages as well as in its draft, with what the given function makes of it.
    /// </summary>
    /// <remarks>
    /// The one place which knows where a chat keeps attachments. Moving a chat, copying it, and
    /// writing it into a backup or reading it back from one all go through here, so none of them
    /// forgets the draft or a kind of message.
    /// </remarks>
    /// <param name="replace">Gives the attachment to keep in place of the given one, or the given one itself when nothing changes.</param>
    public void ReplaceAttachments(Func<FileAttachment, FileAttachment> replace)
    {
        foreach (var content in this.Blocks.Select(block => block.Content).OfType<IContent>())
        {
            for (var index = 0; index < content.FileAttachments.Count; index++)
                content.FileAttachments[index] = replace(content.FileAttachments[index]);
        }

        this.Draft.ReplaceAttachments(replace);
    }

    /// <summary>
    /// Whether one of the messages the chat shows went with attached files.
    /// </summary>
    /// <remarks>
    /// Asked with every rendering of the chat, so it stops at the first such message instead of
    /// collecting them, cf. CollectSentFileAttachments.
    /// </remarks>
    public bool HasSentFileAttachments() => this.BlocksShownToTheUser().Any(block => block.Content!.FileAttachments.Count > 0);

    /// <summary>
    /// Collects the files attached to the messages the chat shows, once for each version of a file that was sent.
    /// </summary>
    /// <remarks>
    /// Every message keeps the text its documents were sent with, see FileAttachment.ProvenanceId, and
    /// the AI receives all of these texts with every request. A file which changed between two messages
    /// therefore reached the AI in two versions, and both are collected; the state of the file their
    /// texts were read from, FileAttachment.Version, tells them apart. A file sent again unchanged is
    /// collected once, with the entry of its latest message. Attachments without a noted state, such
    /// as images and documents which every request reads anew, are told apart by their path alone.
    /// The draft is left out, since the paperclip shows it, and so are the messages the chat hides.
    /// </remarks>
    /// <returns>The attachments, each version of a file once.</returns>
    public HashSet<FileAttachment> CollectSentFileAttachments() => this.BlocksShownToTheUser()
        .OrderByDescending(block => block.Time)
        .SelectMany(block => block.Content!.FileAttachments)
        .DistinctBy(attachment => (attachment.FilePath, attachment.Version))
        .ToHashSet();

    /// <summary>
    /// The messages the chat shows: the same ones the chat component renders.
    /// </summary>
    private IEnumerable<ContentBlock> BlocksShownToTheUser() => this.Blocks.Where(block => block is { HideFromUser: false, Content: not null });

    /// <summary>
    /// Replaces every file path the chat stores with what the given function makes of it.
    /// </summary>
    /// <remarks>
    /// Covers the attachments, cf. ReplaceAttachments, and the images of the messages which are held
    /// by a local path. An attachment whose path the function returns unchanged stays as it is, and
    /// so does one without a path.
    /// </remarks>
    /// <param name="rewrite">Maps a path to its replacement, or returns it unchanged.</param>
    public void RewriteFilePaths(Func<string, string> rewrite)
    {
        this.ReplaceAttachments(attachment =>
        {
            if (string.IsNullOrWhiteSpace(attachment.FilePath))
                return attachment;

            var rewrittenPath = rewrite(attachment.FilePath);
            return rewrittenPath == attachment.FilePath ? attachment : attachment.WithFilePath(rewrittenPath);
        });

        foreach (var image in this.Blocks.Select(block => block.Content).OfType<ContentImage>())
        {
            if (image.SourceType is ContentImageSource.LOCAL_PATH && !string.IsNullOrWhiteSpace(image.Source))
                image.Source = rewrite(image.Source);
        }
    }

    /// <summary>
    /// Finds what a provider reported for this conversation, as long as the report still describes it.
    /// </summary>
    /// <remarks>
    /// A report describes one request: the conversation up to the answer which carries it. It is
    /// worth something only while the thread still is that conversation, so only the last block is
    /// asked, and no earlier answer ever stands in for it. Whatever came after an older report -- a
    /// message whose request was turned down, an answer which is still being written, an answer
    /// without a report of its own -- is missing from that report's number, and the estimate is
    /// closer to the truth than a figure which leaves it out.<br/><br/>
    ///
    /// A report also stops counting when the thread holds a different number of blocks than the
    /// request did, which means an earlier message was deleted, and when the next request goes to
    /// another model, which counts the same conversation with another tokenizer. Editing the last
    /// message or rolling the chat back makes an earlier answer the last block again, with exactly
    /// the blocks it was reported for, so its report counts once more.<br/><br/>
    ///
    /// What goes unnoticed is a change beside the messages: another system prompt, profile, or
    /// selection of tools. That shows only with the next answer. Noticing it would take a
    /// fingerprint of the system prompt as it was sent, after the data sources added to it, which
    /// is a lot of machinery for a number which corrects itself one answer later. The same holds for
    /// the explanation of the notes on earlier answers, which the system prompt gets once the first
    /// answer has a note, see ToolCallHistoryNote. The note of the last answer itself is counted: it
    /// changes with every answer, and the answer goes out with it, see ToolCallHistoryNote.TextForModel.
    /// </remarks>
    /// <param name="model">The model the next request would go to.</param>
    /// <returns>
    /// What the provider reported, together with the answer which followed it, or
    /// ReportedHistory.UNKNOWN when no report describes this conversation.
    /// </returns>
    public ReportedHistory ReportedHistoryFor(Model model)
    {
        if (this.Blocks.Count is 0)
            return ReportedHistory.UNKNOWN;

        if (this.Blocks[^1].Content is not ContentText { IsStreaming: false, ReportedUsage: { } reported } answer)
            return ReportedHistory.UNKNOWN;

        if (reported.BlockCount != this.Blocks.Count)
            return ReportedHistory.UNKNOWN;

        if (!string.Equals(reported.ModelId, model.Id, StringComparison.Ordinal))
            return ReportedHistory.UNKNOWN;

        return ReportedHistory.Of(reported.ToTokenUsage(), ToolCallHistoryNote.TextForModel(this.Blocks[^1], answer.Text));
    }

    /// <summary>
    /// The managed attachments this chat refers to, such as transcripts, in its messages and in its draft.
    /// </summary>
    /// <remarks>
    /// Walks the chat through ReplaceAttachments, which knows every place a chat keeps attachments; nothing is replaced.
    /// </remarks>
    /// <returns>The attachments, in the order of the chat.</returns>
    public List<ManagedAttachment> ManagedAttachments()
    {
        var managedAttachments = new List<ManagedAttachment>();
        this.ReplaceAttachments(attachment =>
        {
            if (attachment is ManagedAttachment managed)
                managedAttachments.Add(managed);

            return attachment;
        });

        return managedAttachments;
    }

    /// <summary>
    /// Attaches files which the tools of an answer handed over to the question the answer belongs to, see ToolExecutionResult.Attachments.
    /// </summary>
    /// <remarks>
    /// The question is the last message of the user before the answer, or the last one of the chat when the answer is
    /// gone, e.g., because it stayed empty when the user stopped it. Its list is replaced as a whole, since the chat
    /// may render it meanwhile.<br/><br/>
    ///
    /// A document from an address of which a message of the chat already holds a document the AI loaded is left out:
    /// two calls of one answer may read the same address, and the chat sends each document once.
    /// </remarks>
    /// <param name="answer">The answer whose tools handed over the attachments.</param>
    /// <param name="attachments">The attachments.</param>
    /// <returns>The attachments left out, whose files the caller deletes: all of them when the chat holds no question.</returns>
    public IReadOnlyList<ManagedAttachment> AttachToQuestion(IContent answer, IReadOnlyList<ManagedAttachment> attachments)
    {
        if (attachments.Count is 0)
            return [];

        var question = this.QuestionOf(answer);
        if (question is null)
            return attachments;

        var loadedAddresses = this.LoadedWebDocuments()
            .Select(document => WebDocumentKey(document.SourceAddress))
            .ToHashSet(StringComparer.Ordinal);

        var keptAttachments = new List<FileAttachment>(question.FileAttachments);
        var leftOut = new List<ManagedAttachment>();
        foreach (var attachment in attachments)
        {
            if (attachment is ManagedWebDocumentAttachment document && !loadedAddresses.Add(WebDocumentKey(document.SourceAddress)))
                leftOut.Add(attachment);
            else
                keptAttachments.Add(attachment);
        }

        question.FileAttachments = keptAttachments;
        return leftOut;
    }

    /// <summary>
    /// Finds the document the AI loaded from an address, which a message of this chat holds already, see ManagedWebDocumentAttachment.
    /// </summary>
    /// <remarks>
    /// Addresses which differ only in what a server never sees, such as the case of the host or a fragment, count as
    /// one, see WebAddresses.CreateRequestKey. A document whose file is gone and whose text was never stored counts as
    /// none, since nothing of it reaches the model anymore.<br/><br/>
    ///
    /// Only messages count. A document which a call of the running answer loaded waits at that answer until it ends,
    /// see AttachToQuestion, so the same answer may load it once more.
    /// </remarks>
    /// <param name="address">The address the AI asks for.</param>
    /// <returns>The document, or null when no message of the chat holds one from this address.</returns>
    public ManagedWebDocumentAttachment? FindLoadedWebDocument(Uri address)
    {
        var key = WebDocumentKey(address.ToString());
        return this.LoadedWebDocuments().LastOrDefault(document => (document.ProvenanceId is not null || document.Exists) && WebDocumentKey(document.SourceAddress) == key);
    }

    /// <summary>
    /// The documents the AI loaded which the messages of this chat hold, see ManagedWebDocumentAttachment.
    /// </summary>
    private IEnumerable<ManagedWebDocumentAttachment> LoadedWebDocuments() => this.Blocks
        .Select(block => block.Content)
        .OfType<IContent>()
        .SelectMany(content => content.FileAttachments)
        .OfType<ManagedWebDocumentAttachment>();

    /// <summary>
    /// Under which key the documents the AI loaded are told apart, see FindLoadedWebDocument.
    /// </summary>
    private static string WebDocumentKey(string address) => WebAddresses.TryCreateRequestKey(address, out var requestKey) ? requestKey : address;

    /// <summary>
    /// The calculation results a tool of this chat may compute with: those of its answers, and those which outlive them.
    /// </summary>
    /// <remarks>
    /// An ID which is none, as only a chat from elsewhere may hold, is left out. The numbers of the IDs decide about the order,
    /// since a later answer may show an old result again.
    /// </remarks>
    /// <returns>The results, the oldest first.</returns>
    public IReadOnlyList<StoredCalculationResult> FindCalculationResults() => this.KeptCalculationResults
        .Concat(this.Blocks.Select(block => block.Content).OfType<ContentText>().SelectMany(text => text.StoredResults))
        .Where(result => CalculationResultId.TryGetNumber(result.Id, out _))
        .DistinctBy(result => result.Id, StringComparer.Ordinal)
        .OrderBy(result => CalculationResultId.TryGetNumber(result.Id, out var number) ? number : 0)
        .ToList();

    /// <summary>
    /// Finds the question an answer belongs to, see AttachToQuestion.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The question, or null when the chat holds none before the answer.</returns>
    private IContent? QuestionOf(IContent answer)
    {
        var answerIndex = this.Blocks.FindLastIndex(block => ReferenceEquals(block.Content, answer));
        for (var index = (answerIndex >= 0 ? answerIndex : this.Blocks.Count) - 1; index >= 0; index--)
        {
            if (this.Blocks[index] is { Role: ChatRole.USER, Content: ContentText question })
                return question;
        }

        return null;
    }

    /// <summary>
    /// Deletes the files of those given managed attachments which this chat no longer refers to.
    /// </summary>
    /// <remarks>
    /// For a chat whose messages were replaced at once, e.g., by their summary when compressing in place, see
    /// ChatCompressionTarget.SAME_CHAT: nothing refers to the attachments of the summarized messages anymore, so their
    /// files would stay behind in the folder of the chat. Take the attachments with ManagedAttachments before the
    /// messages change.
    /// </remarks>
    /// <param name="formerAttachments">The managed attachments the chat referred to before its messages changed.</param>
    public void DeleteManagedAttachmentsNoLongerReferenced(IEnumerable<ManagedAttachment> formerAttachments)
    {
        var keptPaths = this.ManagedAttachments().Select(managed => managed.FilePath).ToHashSet(PathTools.COMPARER);
        foreach (var managed in formerAttachments.Where(managed => !keptPaths.Contains(managed.FilePath)))
            ManagedAttachment.TryDeleteOwnedFile(managed, this.ChatId);
    }

    private void DeleteManagedAttachments(ContentBlock block)
    {
        if (block.Content is not ContentText textContent)
            return;
            
        foreach (var attachment in textContent.FileAttachments)
            ManagedAttachment.TryDeleteOwnedFile(attachment, this.ChatId);
    }

    /// <summary>
    /// Transforms this chat thread to an ERI chat thread.
    /// </summary>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The ERI chat thread.</returns>
    public async Task<Tools.ERIClient.DataModel.ChatThread> ToERIChatThread(CancellationToken token = default)
    {
        //
        // Transform the content blocks:
        //
        var contentBlocks = new List<Tools.ERIClient.DataModel.ContentBlock>(this.Blocks.Count);
        foreach (var block in this.Blocks)
        {
            var (contentData, contentType) = block.Content switch
            {
                ContentImage image => (await image.TryAsBase64(token) is (success: true, { } base64Image) ? base64Image : string.Empty, Tools.ERIClient.DataModel.ContentType.IMAGE),
                ContentText text => (ChatChartMarkdown.WithoutAnchors(text.Text), Tools.ERIClient.DataModel.ContentType.TEXT),
                
                _ => (string.Empty, Tools.ERIClient.DataModel.ContentType.UNKNOWN),
            };
            
            contentBlocks.Add(new Tools.ERIClient.DataModel.ContentBlock
            {
                Role = block.Role switch
                {
                    ChatRole.AI => Role.AI,
                    ChatRole.USER => Role.USER,
                    ChatRole.AGENT => Role.AGENT,
                    ChatRole.SYSTEM => Role.SYSTEM,
                    ChatRole.NONE => Role.NONE,
                    
                    _ => Role.UNKNOWN,
                },
                
                Content = contentData,
                Type = contentType,
            });
        }
        
        return new Tools.ERIClient.DataModel.ChatThread { ContentBlocks = contentBlocks };
    }
}
