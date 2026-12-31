using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json.Serialization;

using AIStudio.Chat.Charts;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.ImageDescriptions;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.RAG;
using AIStudio.Tools.RAG.RAGProcesses;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.Web;

namespace AIStudio.Chat;

/// <summary>
/// Text content in the chat.
/// </summary>
public sealed class ContentText : IContent, IPromptInjectionRecorder
{
    private static readonly ILogger<ContentText> LOGGER = Program.LOGGER_FACTORY.CreateLogger<ContentText>();
    
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ContentText).Namespace, nameof(ContentText));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ContentText).Namespace, nameof(ContentText));
    
    /// <summary>
    /// The minimum time between two streaming events, when the user
    /// enables the energy saving mode.
    /// </summary>
    private static readonly TimeSpan MIN_TIME = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Whether the provider says that the model reasons, from a chunk which said so until the first text after it.
    /// </summary>
    private bool isReasoning;

    /// <summary>
    /// Whether the text holds anything to read besides a think block, see ApplyStreamChunk.
    /// </summary>
    private bool hasReadableText;

    #region Implementation of IContent

    /// <inheritdoc />
    [JsonIgnore]
    public bool InitialRemoteWait { get; set; }

    /// <inheritdoc />
    [JsonIgnore]
    public bool IsStreaming { get; set; }

    /// <summary>
    /// Whether the model thinks right now, as far as the user can tell: its provider says that it reasons, or
    /// nothing has arrived yet which the user may read, as while a model reasons inside think tags.
    /// </summary>
    /// <remarks>
    /// Only while the answer streams, so that it holds however the stream ends: in this class, in the job service of
    /// the chat, or without any stream at all. Both parts are decided once per chunk, see ApplyStreamChunk, and not
    /// with every render of the answer.
    /// </remarks>
    [JsonIgnore]
    public bool IsThinking => this.IsStreaming && (this.isReasoning || !this.hasReadableText);

    /// <summary>
    /// Tells whether the model ended its turn without an answer, so that the text holds no more than a notice of the
    /// app or what the model wrote before its tools ran, see ContentStreamChunk.EndsWithoutAnswer.
    /// </summary>
    /// <remarks>
    /// Only for whoever uses the answer right away, such as an agent which stores it as a result. A stored chat no
    /// longer knows it, and shows the notice like any other text.
    /// </remarks>
    [JsonIgnore]
    public bool EndedWithoutAnswer { get; set; }

    /// <summary>
    /// Why the provider ended this answer before the model was done with it, or null when it did not.
    /// </summary>
    /// <remarks>
    /// Stored with the answer, so that a text which is cut off still says so after the chat was loaded again. Meant for
    /// the user alone: it stays out of the text, and with it out of every request, copy, and export.
    /// </remarks>
    public EarlyAnswerEnd? EarlyEnd { get; set; }

    /// <summary>
    /// Whether a finished answer holds nothing for the user, neither a text nor the reason why there is none.
    /// </summary>
    [JsonIgnore]
    public bool IsEmptyAnswer => string.IsNullOrWhiteSpace(this.Text) && this.EarlyEnd is null;

    /// <inheritdoc />
    [JsonIgnore]
    public Func<Task> StreamingDone { get; set; } = IContent.NO_STREAMING_HANDLER;

    /// <inheritdoc />
    [JsonIgnore]
    public Func<Task> StreamingEvent { get; set; } = IContent.NO_STREAMING_HANDLER;

    /// <inheritdoc />
    public List<Source> Sources { get; set; } = [];
    
    /// <inheritdoc />
    public List<FileAttachment> FileAttachments { get; set; } = [];

    public List<ToolInvocationTrace> ToolInvocations { get; set; } = [];

    /// <summary>
    /// The web addresses the tools returned while this answer came about and which a later message
    /// still shows the model, as request keys, see WebAddresses.CreateRequestKey.
    /// </summary>
    /// <remarks>
    /// Stored with the answer, so that the model may read them again in a later message, also after
    /// a restart, while its free address choice is off, see ChatThread.IsWebAddressGivenToTheModel.
    /// A tool returned them, so the model neither made them up nor wrote anything of the chat into
    /// them; addresses it wrote into the call itself are left out, see ToolCallOutcome.ReturnedWebAddresses.<br/><br/>
    ///
    /// Only those the model can still see later are kept: in the text of the answer, among its
    /// sources, or in the arguments of a call which ran, see EndToolRun. A page a tool read returns
    /// all of its links, often hundreds. Once the result is gone, the model has no way of knowing
    /// them, short of reading the page again, which returns them once more. Storing them all would
    /// only make the chat grow.<br/><br/>
    ///
    /// Kept per answer rather than per chat: an answer which is generated anew takes its addresses
    /// along, and so does one which is deleted, once the chat is opened again, see
    /// ChatThread.RuntimeWebAddressesFromTools.
    /// </remarks>
    public HashSet<string> WebAddressesFromTools { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The web addresses the tools of the running request returned so far, as request keys.
    /// </summary>
    /// <remarks>
    /// Never stored: a chat is saved while its answer is still being written, and would hold every
    /// link of every page read until then. EndToolRun keeps those which a later message shows, in
    /// WebAddressesFromTools.
    /// </remarks>
    [JsonIgnore]
    public HashSet<string> PendingWebAddressesFromTools { get; private set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Notes the web addresses a tool returned for this answer, see PendingWebAddressesFromTools.
    /// </summary>
    /// <param name="requestKeys">The addresses as request keys, see ToolCallOutcome.ReturnedWebAddresses.</param>
    public void KeepWebAddressesFromTools(IEnumerable<string> requestKeys) => this.PendingWebAddressesFromTools.UnionWith(requestKeys);

    /// <summary>
    /// Optional structured data for a specialized visual presentation of this text.
    /// </summary>
    /// <remarks>
    /// The text remains the canonical content sent to providers, copied, and exported. A renderer
    /// which understands the presentation may use its data instead, while every other consumer
    /// safely continues to use the text.
    /// </remarks>
    public ContentPresentation? Presentation { get; set; }

    /// <summary>
    /// The charts a tool placed into this answer, each referenced by an anchor in the text.
    /// </summary>
    /// <remarks>
    /// The text stays canonical: next to each anchor, it holds a Markdown table of the data, which
    /// providers, copying, exporting, and sending on use, see ChatChartMarkdown. Only the chat view
    /// shows the chart instead, and falls back to the table when there is none to show, see FindChart.
    /// </remarks>
    public List<ChatChart> Charts { get; set; } = [];

    /// <summary>
    /// Finds the chart which an anchor in the text names, so that the chat view can show it.
    /// </summary>
    /// <remarks>
    /// A chart is missing in a chat which somebody edited by hand, for example. One which only a newer version of
    /// AI Studio can show counts as missing as well, see ChatChartSpec.IsKnown.
    /// </remarks>
    /// <param name="chartId">The ID of the chart.</param>
    /// <returns>The chart, or null when the title and the table of the text have to stand for it.</returns>
    public ChatChart? FindChart(string? chartId) => this.Charts.FirstOrDefault(chart => chart.Spec.IsKnown && string.Equals(chart.Id, chartId, StringComparison.Ordinal));

    /// <summary>
    /// The calculation results of this answer which lie in files next to the chat, in the order the tools stored them. Among
    /// them are those of earlier answers which the user wanted to see again, see ShowResultTool.
    /// </summary>
    /// <remarks>
    /// The answers own them: once each answer which names a result is deleted, rolled back, or generated anew, its file goes
    /// the next time the chat is stored, see ChatCalculationResults. Until then, tools compute with it by its ID, also in
    /// later messages.<br/><br/>
    ///
    /// Replaced as a whole rather than changed, since the chat may be stored meanwhile, see KeepStoredResults.
    /// </remarks>
    public List<StoredCalculationResult> StoredResults { get; set; } = [];

    /// <summary>
    /// Notes the calculation results which a tool call of this answer stored, or showed again.
    /// </summary>
    /// <remarks>
    /// A result which the answer has already stays with the call which stored it.
    /// </remarks>
    /// <param name="results">The results.</param>
    public void KeepStoredResults(IReadOnlyList<StoredCalculationResult> results)
    {
        if (results.Count > 0)
            this.StoredResults = [..this.StoredResults.Concat(results).DistinctBy(result => result.Id, StringComparer.Ordinal)];
    }

    /// <summary>
    /// Finds the calculation results which the user can look at below this answer, each of them once.
    /// </summary>
    /// <remarks>
    /// An ID which is none, as only a chat from elsewhere may hold, is left out, see ChatThread.FindCalculationResults.
    /// </remarks>
    /// <returns>The results, in the order the tools stored them.</returns>
    public IReadOnlyList<StoredCalculationResult> FindStoredResults() => this.StoredResults
        .Where(result => CalculationResultId.TryGetNumber(result.Id, out _))
        .DistinctBy(result => result.Id, StringComparer.Ordinal)
        .ToList();

    /// <summary>
    /// Finds the calculation results which one tool call of this answer stored.
    /// </summary>
    /// <remarks>
    /// An ID which is none, as only a chat from elsewhere may hold, is left out, see ChatThread.FindCalculationResults.
    /// </remarks>
    /// <param name="toolCallId">The ID of the call.</param>
    /// <returns>The results, in the order the tool stored them.</returns>
    public IReadOnlyList<StoredCalculationResult> FindStoredResults(string toolCallId) => this.StoredResults
        .Where(result => string.Equals(result.ToolCallId, toolCallId, StringComparison.Ordinal) && CalculationResultId.TryGetNumber(result.Id, out _))
        .ToList();

    /// <summary>
    /// The passages the data sources handed to the AI for this answer, as the AI received them.
    /// </summary>
    /// <remarks>
    /// Stored with the answer, so the user can still read what it rests on after the chat was
    /// reloaded. Each passage belongs to one of the sources, see SourcePassageExtensions.GetPassagesOf.
    /// Empty for every answer written before passages were kept, and for every answer no data
    /// source contributed to.
    /// </remarks>
    public List<SourcePassage> SourcePassages { get; set; } = [];

    /// <summary>
    /// Adds sources to this answer, together with the passages the AI received from them.
    /// </summary>
    /// <remarks>
    /// Both at once, because the title of a source names where its passages are, see
    /// SourcePassageExtensions.NamePassagesInTitles. A passage added on its own would leave a title
    /// behind which names only the pages known before it. Both lists are replaced as a whole rather
    /// than changed, as in StoreReceivedContentAsync: the user interface may read them meanwhile.
    /// </remarks>
    /// <param name="sources">The sources to add.</param>
    /// <param name="passages">The passages to add.</param>
    public void AddSources(IEnumerable<ISource> sources, IEnumerable<SourcePassage> passages)
    {
        var mergedSources = new List<Source>(this.Sources);
        mergedSources.MergeSources(sources);

        var mergedPassages = new List<SourcePassage>(this.SourcePassages);
        mergedPassages.MergePassages(passages);
        mergedSources.NamePassagesInTitles(mergedPassages);

        // The passages first, so that every source the user interface finds has its passages:
        this.SourcePassages = mergedPassages;
        this.Sources = mergedSources;
    }

    /// <summary>
    /// The possible prompt injections removed from the content this answer rests on, with one record per source.
    /// </summary>
    /// <remarks>
    /// Stored with the answer, so the user can still read them after the chat was reloaded. Meant for
    /// the user alone: the quotes are what the filter kept away from the AI, so they go into no
    /// request. Replaced as a whole rather than changed, since the user interface may read the list
    /// meanwhile.
    /// </remarks>
    public List<PromptInjectionRecord> PromptInjections { get; set; } = [];

    private readonly Lock promptInjectionsLock = new();

    /// <summary>
    /// The results noted for this answer so far, to tell apart one which comes in twice.
    /// </summary>
    /// <remarks>
    /// Every round of a request with tools reads the attached documents anew, and a tool may read one
    /// page twice. Read and written under the lock only.
    /// </remarks>
    private readonly HashSet<PromptInjectionScanResult> recordedPromptInjections = [];

    /// <inheritdoc />
    public bool RecordPromptInjections(PromptInjectionScanResult result)
    {
        lock (this.promptInjectionsLock)
        {
            if (!this.recordedPromptInjections.Add(result))
                return false;

            this.PromptInjections = this.PromptInjections.Including(result);
            return true;
        }
    }

    /// <summary>
    /// Whether the user was told that a text stays in the chat file, since the provenance store could not take it.
    /// </summary>
    /// <remarks>
    /// Once per run of the app: a store which cannot be written stays so for a while, and a message
    /// with every answer would tell the user nothing new.
    /// </remarks>
    private static int UNSTORED_CONTENT_REPORTED;

    /// <summary>
    /// Moves what the AI received for this answer into the provenance store, so the chat keeps only references to it.
    /// </summary>
    /// <remarks>
    /// Called once the answer is complete, also when it was stopped or failed: until then, a passage
    /// found twice is told apart by its text, see SourcePassageExtensions.MergePassages, and only the
    /// passages which made it into the answer get stored. Nothing here may stop the answer from being
    /// stored, so every failure ends in the passages keeping their texts.
    /// </remarks>
    /// <param name="chatId">The chat this answer belongs to.</param>
    public async Task StoreReceivedContentAsync(Guid chatId)
    {
        try
        {
            // Most answers, those of the AI operations among them, received nothing to store, and need no database:
            if (!this.SourcePassages.Any(passage => passage.HoldsTextsToStore))
                return;

            if (await ChatProvenance.GetStoreAsync() is { } store && await this.StoreReceivedContentAsync(store, chatId))
                return;
        }
        catch (Exception exception)
        {
            LOGGER.LogError(exception, "Failed to store what the AI received for an answer of the chat '{ChatId}'. It stays in the chat file.", chatId);
        }

        if (Interlocked.Exchange(ref UNSTORED_CONTENT_REPORTED, 1) is 0)
            await MessageBus.INSTANCE.SendWarning(new(AppIcons.PROVENANCE_STORE, TA("AI Studio could not store what the AI received separately from your chat. It remains in the chat itself, so you can still read it.")));
    }

    /// <summary>
    /// Moves what the AI received for this answer into the given provenance store.
    /// </summary>
    /// <remarks>
    /// The list of passages is replaced as a whole rather than changed: the user interface may read
    /// it meanwhile. A passage which the store could not take keeps its texts.
    /// </remarks>
    /// <param name="store">The provenance store.</param>
    /// <param name="chatId">The chat this answer belongs to.</param>
    /// <returns>True when everything was stored, false when something stays in the chat itself.</returns>
    internal async Task<bool> StoreReceivedContentAsync(ProvenanceStoreClient store, Guid chatId)
    {
        var allStored = true;
        var passages = new List<SourcePassage>(this.SourcePassages.Count);
        foreach (var passage in this.SourcePassages)
        {
            if (!passage.HoldsTextsToStore)
            {
                passages.Add(passage);
                continue;
            }

            Guid? provenanceId = null;
            try
            {
                // Not cancellable: the answer is complete, also when the user stopped it.
                provenanceId = await store.StoreAsync(chatId, passage.ProvenanceKind, passage.Text, passage.SurroundingContent, CancellationToken.None);
            }
            catch (Exception exception)
            {
                LOGGER.LogWarning(exception, "Failed to store a passage of the source '{SourceUrl}'. It stays in the chat file.", passage.SourceUrl);
            }

            if (provenanceId is null)
            {
                allStored = false;
                passages.Add(passage);
                continue;
            }

            passages.Add(passage with { ProvenanceId = provenanceId, Text = string.Empty, SurroundingContent = [] });
        }

        this.SourcePassages = passages;
        return allStored;
    }

    /// <summary>
    /// What the provider said everything sent along with this answer cost, where it said anything.
    /// </summary>
    /// <remarks>
    /// Kept on the answer rather than beside the chat, so that it is stored, loaded, and exported
    /// with the message it belongs to -- and so that it goes away when the message does. An edited
    /// or regenerated answer removes its block, which removes these numbers with it. Null for every
    /// answer written before this was recorded, and at every provider which reports nothing.
    ///
    /// Having a report is not the same as the report still being true. Whether it still describes
    /// the conversation is decided by ChatThread.ReportedHistoryFor, which looks at the thread around
    /// the answer, not just at the answer.
    /// </remarks>
    public ReportedTokenUsage? ReportedUsage { get; set; }

    [JsonIgnore]
    public ToolRuntimeStatus ToolRuntimeStatus { get; set; } = new();

    /// <summary>
    /// The tool call which waits for the user to confirm it, or null when none does.
    /// </summary>
    [JsonIgnore]
    public ToolApprovalRequest? PendingToolApproval { get; set; }

    /// <summary>
    /// What the tool conversation of the running request adds to it, as far as it has got.
    /// </summary>
    /// <remarks>
    /// A model which calls tools asks several times before it answers, and every one of those
    /// requests carries everything the tools returned so far -- up to three hundred thousand
    /// characters of it. None of that is in this block's text, and none of it is in the traces
    /// either: those say what happened, not what it costs. So it is kept here, where whoever
    /// counts the conversation walks past anyway.<br/><br/>
    /// Replaced as a whole, never appended to: it is written by the thread which runs the tools
    /// and read by the one which renders, and an exchange leaves the reader with a list which was
    /// true at some moment rather than with one being rewritten under it.<br/><br/>
    /// Gone when the answer is there, and never persisted. The accumulated tool conversation lives
    /// in the provider adapter, which is created for one request and dropped with it -- so the next
    /// request does not carry it, and a number which still counted it would promise a cost nobody
    /// is going to pay.
    /// </remarks>
    [JsonIgnore]
    public IReadOnlyList<string> PendingToolConversation { get; set; } = [];

    /// <summary>
    /// The attachments the tools of the running request handed over, see ToolExecutionResult.Attachments.
    /// </summary>
    private readonly ConcurrentQueue<ManagedAttachment> attachmentsFromTools = new();

    /// <summary>
    /// The sources and passages the tools of the running request contributed so far, see KeepWhatTheToolsContributed.
    /// </summary>
    private ContentStreamChunk? contributionOfTools;

    /// <summary>
    /// Keeps the sources and passages the tools of the running request contributed so far, until the answer ends.
    /// </summary>
    /// <remarks>
    /// They go out with the last chunk of the request, see ToolCallingLoop. That chunk never arrives when the provider
    /// fails, and the job service refuses it once the user stopped the answer, see AIJobService. EndToolRun adds them
    /// therefore, however the answer ended; what the last chunk brought already is not added twice. Replaced as a whole,
    /// since the thread which runs the tools writes it and the one which ends the answer takes it.
    /// </remarks>
    /// <param name="contribution">The chunk which would go out last, with all sources and passages so far.</param>
    public void KeepWhatTheToolsContributed(ContentStreamChunk contribution) => Volatile.Write(ref this.contributionOfTools, contribution);

    /// <summary>
    /// Keeps attachments a tool handed over, until the answer ends and its question gets them.
    /// </summary>
    /// <param name="attachments">The attachments.</param>
    public void KeepAttachmentsFromTools(IEnumerable<ManagedAttachment> attachments)
    {
        foreach (var attachment in attachments)
            this.attachmentsFromTools.Enqueue(attachment);
    }

    /// <summary>
    /// Takes the attachments the tools handed over, which the question of the answer gets, see ChatThread.AttachToQuestion.
    /// </summary>
    /// <returns>The attachments, in the order the tools handed them over. Each is taken once.</returns>
    public IReadOnlyList<ManagedAttachment> TakeAttachmentsFromTools()
    {
        var taken = new List<ManagedAttachment>();
        while (this.attachmentsFromTools.TryDequeue(out var attachment))
            taken.Add(attachment);

        return taken;
    }

    /// <summary>
    /// Clears what the previous run of the tools left behind.
    /// </summary>
    /// <remarks>
    /// All parts at once, because all belong to one request: the traces the user reads, the
    /// payload the counting needs, and the web addresses the tools returned. They were cleared
    /// separately for exactly as long as there was only one of them.
    /// </remarks>
    public void BeginToolRun()
    {
        this.contributionOfTools = null;
        this.ToolInvocations.Clear();
        this.WebAddressesFromTools = new(StringComparer.Ordinal);
        this.PendingWebAddressesFromTools = new(StringComparer.Ordinal);
        this.PendingToolConversation = [];

        // A chart stays as long as its anchor stays in the text, e.g., of an answer which is continued:
        this.Charts.RemoveAll(chart => !this.Text.Contains(ChatChartMarkdown.Anchor(chart.Id), StringComparison.Ordinal));

        // The text of an answer which is continued may rest on its results, or name their IDs:
        if (string.IsNullOrWhiteSpace(this.Text))
            this.StoredResults = [];
    }

    /// <summary>
    /// Says that no request is running anymore.
    /// </summary>
    /// <remarks>
    /// The traces stay -- they are what the user reads afterwards to see how the answer came
    /// about. What goes is the payload, which belonged to a request that is over.<br/><br/>
    ///
    /// Of the web addresses the tools returned, the answer keeps those which a later message still
    /// shows the model, see WebAddressesFromTools. The set is replaced as a whole, since the chat
    /// may be saved meanwhile. Whoever ends a request may call this once more, which keeps what the
    /// first call kept.
    /// </remarks>
    public void EndToolRun()
    {
        //
        // Taken once, so that a second call adds nothing to passages which were stored meanwhile. Before the web
        // addresses, which look at the sources:
        //
        if (Interlocked.Exchange(ref this.contributionOfTools, null) is { } contribution)
            this.AddSources(contribution.Sources, contribution.Passages);

        this.PendingToolConversation = [];

        var shownLater = this.FindRequestKeysShownLater();
        var kept = new HashSet<string>(StringComparer.Ordinal);
        kept.UnionWith(this.WebAddressesFromTools.Where(shownLater.Contains));
        kept.UnionWith(this.PendingWebAddressesFromTools.Where(shownLater.Contains));

        this.WebAddressesFromTools = kept;
        this.PendingWebAddressesFromTools = new(StringComparer.Ordinal);
    }

    /// <summary>
    /// The request keys of the web addresses a later message shows the model with this answer.
    /// </summary>
    /// <remarks>
    /// Those in its text, those of its sources, and those in the arguments of its calls which ran,
    /// as the note in front of the answer names them, see ToolCallHistoryNote. The values of
    /// sensitive arguments do not count, since the note hides them.
    /// </remarks>
    private HashSet<string> FindRequestKeysShownLater()
    {
        var texts = new List<string> { this.Text };
        texts.AddRange(this.Sources.Select(source => source.URL));
        foreach (var trace in this.ToolInvocations.Where(trace => trace is { Status: ToolInvocationTraceStatus.SUCCESS, WasExecuted: true }))
            texts.AddRange(trace.FindKeptTexts());

        var requestKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var address in texts.SelectMany(WebAddresses.Find))
        {
            if (WebAddresses.TryCreateRequestKey(address, out var requestKey))
                requestKeys.Add(requestKey);
        }

        return requestKeys;
    }

    /// <summary>
    /// Keeps what the provider says the request behind this answer cost.
    /// </summary>
    /// <remarks>
    /// The one place where a stream's usage becomes part of the answer, for every path which writes
    /// one. It arrives on one line of the stream, usually the last one, and only where the provider
    /// reports it at all -- so a usage which states nothing leaves what was reported before alone.
    /// </remarks>
    /// <param name="usage">What the current chunk of the stream says, which is mostly nothing.</param>
    /// <param name="modelId">The model the request went to.</param>
    /// <param name="blockCount">How many blocks the conversation had when the request went out, this answer included.</param>
    public void RecordReportedUsage(TokenUsage usage, string modelId, int blockCount)
    {
        if (!usage.IsKnown)
            return;

        this.ReportedUsage = new()
        {
            PromptTokens = usage.PromptTokens,
            ModelId = modelId,
            BlockCount = blockCount,
        };
    }

    /// <summary>
    /// Adds what one chunk of the stream brings to this answer: its text, its sources together with
    /// their passages, and what the provider says the request cost. A chunk may also take back text
    /// which arrived before it.
    /// </summary>
    /// <remarks>
    /// The chat and the job service both write answers from a stream, and they used to do so step
    /// by step each. A step one of them missed, such as the passages, would have been missing from
    /// every answer written that way.
    /// </remarks>
    /// <param name="chunk">The chunk of the stream.</param>
    /// <param name="modelId">The model the request went to.</param>
    /// <param name="blockCount">How many blocks the conversation had when the request went out, this answer included.</param>
    public void ApplyStreamChunk(ContentStreamChunk chunk, string modelId, int blockCount)
    {
        // The first chunk ends the waiting animation:
        this.InitialRemoteWait = false;
        this.IsStreaming = true;

        // Reasoning lasts until the first text after it:
        if (chunk.IsReasoning)
            this.isReasoning = true;
        else if (!string.IsNullOrEmpty(chunk.Content))
            this.isReasoning = false;

        //
        // An unusable part of the answer goes away before its replacement arrives. It may have been all there was to
        // read, so that the model thinks again as far as the user can tell:
        //
        if (chunk.CharactersTakenBack > 0)
        {
            this.Text = this.Text[..Math.Max(0, this.Text.Length - chunk.CharactersTakenBack)];
            this.hasReadableText = false;
        }

        this.Text += chunk;

        // Apart from what was taken back, the text only grows while it streams, so once there is something to read, there always is:
        if (!this.hasReadableText)
            this.hasReadableText = this.Text.HasTextBeyondThinkTags;

        if (chunk.EndsWithoutAnswer)
            this.EndedWithoutAnswer = true;

        if (chunk.EarlyEnd is not null)
            this.EarlyEnd = chunk.EarlyEnd;

        if (chunk.Sources.Count > 0 || chunk.Passages.Count > 0)
            this.AddSources(chunk.Sources, chunk.Passages);

        if (chunk.Charts.Count > 0)
            this.Charts.AddRange(chunk.Charts);

        this.RecordReportedUsage(chunk.Usage, modelId, blockCount);
    }

    /// <inheritdoc />
    public async Task<ChatThread> CreateFromProviderAsync(IProvider provider, Model chatModel, IContent? lastUserPrompt, ChatThread? chatThread, CancellationToken token = default)
    {
        if(chatThread is null)
        {
            await this.CompleteWithoutStreaming();
            return new();
        }
        
        if(!chatThread.IsLLMProviderAllowed(provider))
        {
            LOGGER.LogError("The provider is not allowed for this chat thread due to a prohibition of the organization, data security, or confidence-level requirements. Skipping the AI process.");
            await this.CompleteWithoutStreaming();
            return chatThread;
        }

        if(!await this.CheckSelectedModelAvailability(provider, chatModel, token))
        {
            await this.CompleteWithoutStreaming();
            return chatThread;
        }

        // Call the RAG process. Right now, we only have one RAG process:
        if (lastUserPrompt is not null)
        {
            try
            {
                var rag = new AISrcSelWithRetCtxVal();
                chatThread = await rag.ProcessAsync(provider, chatModel, lastUserPrompt, chatThread, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                //
                // The user canceled the request. That is not an error, and it must not reach the
                // user as one. We do not rethrow here: the streaming task below observes the same
                // token and ends the request itself, which keeps its finally block intact. That
                // block is what tells the UI that the streaming is over.
                //
                LOGGER.LogInformation("The RAG process was canceled before the answer was requested.");
            }
            catch (Exception e)
            {
                LOGGER.LogError(e, "Skipping the RAG process due to an error.");

                //
                // The answer is about to be created without the data the user expected it to use.
                // Without this message, that answer is indistinguishable from one that did use it:
                //
                await MessageBus.INSTANCE.SendWarning(new(AppIcons.DATA_SOURCE, TA("Your data sources could not be used. This answer was created without them.")));
            }
        }

        // After the RAG process, whose data may restrict which providers see the content, the attached images included:
        if (!chatThread.RuntimeImagesArePrepared && chatThread.Blocks.Any(block => block.Content?.FileAttachments.ContainsImages() is true))
        {
            try
            {
                await Program.SERVICE_PROVIDER.GetRequiredService<AttachedImageService>().PrepareAsync(chatThread, provider.CreateSettingsProvider(chatModel), this, hidesModelIdentity: provider.HidesIdentity, token: token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // The streaming task below ends the canceled request, see the RAG process above:
                LOGGER.LogInformation("Preparing the attached images was canceled before the answer was requested.");
            }
        }

        // Store the last time we got a response. We use this later
        // to determine whether we should notify the UI about the
        // new content or not. Depends on the energy saving mode
        // the user chose.
        var last = DateTimeOffset.Now;

        // Get the settings manager:
        var settings = Program.SERVICE_PROVIDER.GetService<SettingsManager>()!;

        // What the request carries, for telling later whether a report still describes this chat:
        var blocksSent = chatThread.Blocks.Count;

        //
        // How long the answer takes, in three parts: the wait for its first chunk, which is the
        // model reading the request and thinking; the streaming afterward; and how much of that
        // the UI took to show it. Only these parts tell a slow model from a slow UI:
        //
        var requestStartedAt = Stopwatch.GetTimestamp();
        TimeSpan? timeToFirstChunk = null;
        var chunkCount = 0;
        var uiDuration = TimeSpan.Zero;

        async Task NotifyStreamingAsync()
        {
            var notifyingStartedAt = Stopwatch.GetTimestamp();
            await this.StreamingEvent();
            uiDuration += Stopwatch.GetElapsedTime(notifyingStartedAt);
        }

        // Start another thread by using a task to uncouple
        // the UI thread from the AI processing:
        try
        {
            await Task.Run(async () =>
            {
                try
                {
                    // We show the waiting animation until we get the first response:
                    this.InitialRemoteWait = true;

                    // Iterate over the responses from the AI:
                    await foreach (var contentStreamChunk in provider.StreamChatCompletion(chatModel, chatThread, settings, token))
                    {
                        // When the user cancels the request, we stop the loop:
                        if (token.IsCancellationRequested)
                            break;

                        chunkCount++;
                        timeToFirstChunk ??= Stopwatch.GetElapsedTime(requestStartedAt);

                        // Add the response, its sources, and what it cost:
                        this.ApplyStreamChunk(contentStreamChunk, chatModel.Id, blocksSent);

                        // Notify the UI that the content has changed,
                        // depending on the energy saving mode:
                        var now = DateTimeOffset.Now;
                        switch (settings.ConfigurationData.App.IsSavingEnergy)
                        {
                            // Energy saving mode is off. We notify the UI
                            // as fast as possible -- no matter the odds:
                            case false:
                                await NotifyStreamingAsync();
                                break;

                            // Energy saving mode is on. We notify the UI
                            // only when the time between two events is
                            // greater than the minimum time:
                            case true when now - last > MIN_TIME:
                                last = now;
                                await NotifyStreamingAsync();
                                break;
                        }
                    }
                }
                finally
                {
                    // Stop the waiting animation (in case the loop
                    // was stopped, or no content was received):
                    this.InitialRemoteWait = false;
                    this.IsStreaming = false;
                }
            }, token);
        }
        finally
        {
            var requestDuration = Stopwatch.GetElapsedTime(requestStartedAt);
            if (timeToFirstChunk is { } firstChunkAfter)
                LOGGER.LogInformation("The answer of model '{ModelId}' from '{ProviderInstanceName}' took {RequestSeconds:F1} s: {FirstChunkSeconds:F1} s until its first chunk, then {ChunkCount} chunks with {CharacterCount} characters, which the UI took {UISeconds:F1} s to show.", chatModel.Id, provider.InstanceName, requestDuration.TotalSeconds, firstChunkAfter.TotalSeconds, chunkCount, this.Text.Length, uiDuration.TotalSeconds);
            else
                LOGGER.LogInformation("The model '{ModelId}' from '{ProviderInstanceName}' sent no answer within {RequestSeconds:F1} s.", chatModel.Id, provider.InstanceName, requestDuration.TotalSeconds);

            this.Text = this.Text.RemoveTextNotMeantForUser().Trim();
            this.EndToolRun();

            // Before whoever is told next stores the chat, so that it refers to what the AI received instead of holding it:
            await this.StoreReceivedContentAsync(chatThread.ChatId);

            // Inform the UI that the streaming is done:
            await this.StreamingDone();
        }

        return chatThread;
    }

    private async Task CompleteWithoutStreaming()
    {
        this.InitialRemoteWait = false;
        this.IsStreaming = false;
        await this.StreamingDone();
    }

    private async Task<bool> CheckSelectedModelAvailability(IProvider provider, Model chatModel, CancellationToken token = default)
    {
        if(chatModel.IsSystemModel)
            return true;

        if (string.IsNullOrWhiteSpace(chatModel.Id))
        {
            LOGGER.LogWarning("Skipping AI request because model ID is null or white space.");
            return false;
        }

        if (!provider.HasModelLoadingCapability)
            return true;

        IReadOnlyList<Model> loadedModels;
        try
        {
            var modelLoadResult = await provider.GetTextModels(token: token);
            if (!modelLoadResult.Success)
            {
                var userMessage = modelLoadResult.FailureReason.ToUserMessage(provider.NameForUser);
                if (!string.IsNullOrWhiteSpace(userMessage))
                    await MessageBus.INSTANCE.SendError(new(AppIcons.PROVIDER_ERROR, userMessage));

                LOGGER.LogWarning("Skipping selected model availability check for '{ProviderInstanceName}' (provider={ProviderType}) because loading the model list failed with reason {FailureReason}.", provider.InstanceName, provider.Provider, modelLoadResult.FailureReason);
                return false;
            }

            loadedModels = modelLoadResult.Models;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception e)
        {
            LOGGER.LogWarning(e, "Skipping selected model availability check for '{ProviderInstanceName}' (provider={ProviderType}) because the model list could not be loaded.", provider.InstanceName, provider.Provider);
            return true;
        }

        var availableModels = loadedModels.Where(model => !string.IsNullOrWhiteSpace(model.Id)).ToList();
        if (availableModels.Count == 0)
        {
            var emptyModelsMessage = string.Format(
                TB("We could load models from '{0}', but the provider did not return any usable text models."),
                provider.NameForUser);

            await MessageBus.INSTANCE.SendError(new(AppIcons.PROVIDER_ERROR, emptyModelsMessage));
            LOGGER.LogWarning("Skipping AI request because there are no models available from '{ProviderInstanceName}' (provider={ProviderType}).", provider.InstanceName, provider.Provider);
            return false;
        }

        if(availableModels.ContainsModel(chatModel))
            return true;
        
        var message = string.Format(
            TA("The selected model '{0}' is no longer available from '{1}' (provider={2}). Please adapt your provider settings."),
            provider.ModelNameForUser(chatModel),
            provider.NameForUser,
            provider.TypeForUser);
        
        await MessageBus.INSTANCE.SendError(new(AppIcons.PROVIDER_ERROR, message));
        LOGGER.LogWarning("Skipping AI request because model '{ModelId}' is not available from '{ProviderInstanceName}' (provider={ProviderType}).", chatModel.Id, provider.InstanceName, provider.Provider);
        return false;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The reported usage stays behind on purpose. A clone continues somewhere else -- as the
    /// example conversation of a chat template, or as an assistant's conversation carried over into
    /// a chat -- with another system prompt around it, and what the provider stated was for the
    /// request this answer came out of.
    /// </remarks>
    public IContent DeepClone() => new ContentText
    {
        Text = this.Text,
        InitialRemoteWait = this.InitialRemoteWait,
        IsStreaming = this.IsStreaming,
        EndedWithoutAnswer = this.EndedWithoutAnswer,
        EarlyEnd = this.EarlyEnd is null ? null : this.EarlyEnd with { },
        Sources = [..this.Sources],
        SourcePassages = [..this.SourcePassages],
        PromptInjections = [..this.PromptInjections],
        FileAttachments = [..this.FileAttachments],
        RuntimeImageQuestion = this.RuntimeImageQuestion,
        WebAddressesFromTools = new HashSet<string>(this.WebAddressesFromTools, StringComparer.Ordinal),
        Presentation = this.Presentation?.DeepClone(),
        Charts = [..this.Charts.Select(chart => chart.DeepClone())],
        StoredResults = [..this.StoredResults],
        ToolInvocations = [..this.ToolInvocations.Select(x => new ToolInvocationTrace
        {
            Order = x.Order,
            ToolId = x.ToolId,
            ToolName = x.ToolName,
            ToolIcon = x.ToolIcon,
            ToolCallId = x.ToolCallId,
            Status = x.Status,
            WasExecuted = x.WasExecuted,
            StatusMessage = x.StatusMessage,
            Approval = x.Approval,
            Arguments = new Dictionary<string, string>(x.Arguments, StringComparer.Ordinal),
            ArgumentsJson = x.ArgumentsJson,
            WrittenFiles = [..x.WrittenFiles],
            MailboxChangeIds = [..x.MailboxChangeIds],
            ComputedFormulas = x.ComputedFormulas,
            Result = x.Result,
            JsonResult = x.JsonResult?.DeepClone(),
        })],
    };

    #endregion

    /// <summary>
    /// The web addresses in the documents attached to this message, and in the descriptions of its
    /// attached images, as request keys, see WebAddresses.CreateRequestKey.
    /// </summary>
    /// <remarks>
    /// The texts of the documents are known only when a message is sent, from the provenance store
    /// or from the disk, so their addresses are collected right then, see PrepareTextContentForAI,
    /// and count as given to the model, see ChatThread.IsWebAddressGivenToTheModel. Not stored:
    /// every request collects them anew from what it sends.<br/><br/>
    ///
    /// An address on a photographed sign counts like one in a document, since whoever described the
    /// image read nothing else. Whoever answered a question about it read the message as well, and an
    /// image could make a model put that message into an address, so those in an answer never count.
    /// </remarks>
    [JsonIgnore]
    public IReadOnlySet<string> RuntimeAttachmentWebAddresses { get; internal set; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// The images attached to this message, in its order.
    /// </summary>
    internal IReadOnlyList<FileAttachment> AttachedImages => [..this.FileAttachments.Where(attachment => attachment.IsImage)];

    /// <summary>
    /// What the running request does with the attached images, see AttachedImageService.PrepareAsync.
    /// </summary>
    /// <remarks>
    /// Every request decides anew, since the settings and the provider may change in between. Until it did, no image leaves
    /// AI Studio, see ListContentBlockExtensions.BuildMessagesAsync.
    /// </remarks>
    [JsonIgnore]
    public PreparedImages RuntimePreparedImages { get; internal set; } = PreparedImages.NOT_PREPARED;

    /// <summary>
    /// The provider whose model describes the attached images before this answer is requested; null while nobody does.
    /// </summary>
    /// <remarks>
    /// Describing takes a while and sends the images to a model which the user may not have expected, so the waiting
    /// answer names it, see AttachedImageService.PrepareAsync.
    /// </remarks>
    [JsonIgnore]
    public AIStudio.Settings.Provider? RuntimeImageDescriber { get; internal set; }

    /// <summary>
    /// What the model which describes the attached images is asked about them; empty for nothing in particular, and null
    /// when the message itself decides.
    /// </summary>
    /// <remarks>
    /// For the prompts of an assistant, which name here what their task needs to know about an image. While it is null, a
    /// message which the user wrote in a chat is the question itself, see ChatThread.RuntimeUserMessagesAreQuestions.
    /// </remarks>
    [JsonIgnore]
    public string? RuntimeImageQuestion { get; set; }

    /// <summary>
    /// Whether this message holds attached documents which were never stored, see StoreAttachedDocumentsAsync.
    /// </summary>
    /// <param name="readChangedAgain">Whether documents whose files changed since they were stored count as well, see DataChat.ReadChangedAttachmentsAgain.</param>
    internal bool HasDocumentsToStore(bool readChangedAgain) => this.FileAttachments.Any(attachment => IsToStore(attachment, readChangedAgain));

    /// <summary>
    /// Whether an attachment is a document to read and store: one which was never stored, or, when
    /// the user chose so, one whose file changed since.
    /// </summary>
    private static bool IsToStore(FileAttachment attachment, bool readChangedAgain) => attachment.Type is FileAttachmentType.DOCUMENT && (attachment.ProvenanceId is null || readChangedAgain && attachment.ChangedSinceStored());

    /// <summary>
    /// Stores the attached documents of this message which were never sent, reading each one from the disk once.
    /// </summary>
    /// <remarks>
    /// A document which cannot be read or stored right now keeps no entry: the message reads it when
    /// it is built, as every message did before, and tells the user then what went wrong. The list of
    /// attachments is replaced as a whole rather than changed, since the user interface may read it
    /// meanwhile.
    /// </remarks>
    /// <param name="store">The provenance store.</param>
    /// <param name="chatId">The chat of this message.</param>
    /// <param name="rustService">The runtime, which reads the documents.</param>
    /// <param name="reportingScope">The request the documents are read for, which tells the user once about everything filtered out of them.</param>
    /// <param name="readChangedAgain">Whether documents whose files changed since they were stored are read again, see DataChat.ReadChangedAttachmentsAgain.</param>
    internal async Task StoreAttachedDocumentsAsync(ProvenanceStoreClient store, Guid chatId, RustService rustService, PromptInjectionReportingScope? reportingScope, bool readChangedAgain)
    {
        var attachments = new List<FileAttachment>(this.FileAttachments.Count);
        var changed = false;
        foreach (var attachment in this.FileAttachments)
        {
            var storedAttachment = await StoreAttachedDocumentAsync(attachment, store, chatId, rustService, reportingScope, readChangedAgain);
            changed |= !ReferenceEquals(storedAttachment, attachment);
            attachments.Add(storedAttachment);
        }

        if (changed)
            this.FileAttachments = attachments;
    }

    /// <summary>
    /// Stores one attached document which was never sent, or whose file changed since, when the user chose so.
    /// </summary>
    /// <remarks>
    /// A document read again gets an entry of its own: the one before belongs to what the AI
    /// received then, and the cleanup at the next start removes it once nothing refers to it.
    /// </remarks>
    /// <returns>The attachment with the entry of its text, or the attachment as it was when there is nothing to store, or nothing could be.</returns>
    private static async Task<FileAttachment> StoreAttachedDocumentAsync(FileAttachment attachment, ProvenanceStoreClient store, Guid chatId, RustService rustService, PromptInjectionReportingScope? reportingScope, bool readChangedAgain)
    {
        if (!IsToStore(attachment, readChangedAgain))
            return attachment;

        var document = attachment.Normalize();
        if (document.Type is not FileAttachmentType.DOCUMENT || !document.Exists)
            return attachment;

        try
        {
            // Quietly: building the message tells the user about a missing Pandoc, when it reads the document after all.
            if (FileTypes.RequiresPandoc(document.FilePath))
            {
                var pandocState = await Pandoc.CheckAvailabilityAsync(rustService, showMessages: false, showSuccessMessage: false);
                if (pandocState is not { IsAvailable: true, CheckWasSuccessful: true })
                    return attachment;
            }

            // Taken before reading, so that a change while reading counts as a change:
            var version = FileVersion.Of(document.FilePath);
            var extraction = await rustService.ReadArbitraryFileData(document.FilePath, int.MaxValue, reportingScope: reportingScope);
            if (!extraction.HasUsableContent)
                return attachment;

            // Told here, since no later request reads the document again:
            await ReportIncompleteReadingAsync(document, extraction);

            // Not cancellable: what was read is what the request sends.
            var provenanceId = await store.StoreAsync(chatId, ProvenanceKind.ATTACHMENT, extraction.Content, null, CancellationToken.None);
            return provenanceId is null ? attachment : attachment with { ProvenanceId = provenanceId, Version = version };
        }
        catch (Exception exception)
        {
            LOGGER.LogWarning(exception, "Failed to store the file attachment '{FilePath}'. It is read from the disk with every request.", document.FilePath);
            return attachment;
        }
    }

    /// <summary>
    /// Tells the user when a document could be read, but not as it should have been.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="extraction">What reading it gave.</param>
    private static async Task ReportIncompleteReadingAsync(FileAttachment document, FileExtractionResult extraction)
    {
        //
        // The file is usable, but we lost parts of it. The user has to know which
        // parts are missing, because the answer will be based on the rest.
        //
        if (extraction.Outcome is FileExtractionOutcome.PARTIAL)
        {
            LOGGER.LogWarning("Parts of the file attachment '{FilePath}' could not be read: pages={FailedPages}.", document.FilePath, string.Join(", ", extraction.FailedPages));
            await MessageBus.INSTANCE.SendWarning(new(AppIcons.DOCUMENT, extraction.ToPartialUserMessage(document.FileName)));
        }

        // The file was read correctly, but its extension lies about what it contains:
        if (extraction.HasExtensionMismatch)
        {
            LOGGER.LogWarning("The file attachment '{FilePath}' is actually a '{DetectedFormat}'.", document.FilePath, extraction.DetectedFormat);
            await MessageBus.INSTANCE.SendWarning(new(AppIcons.FILE_TYPE_MISMATCH, extraction.ToExtensionMismatchUserMessage(document.FileName)));
        }
    }

    /// <summary>
    /// Reads the stored texts of the attached documents.
    /// </summary>
    /// <param name="attachments">The documents. AttachedImageService reads the stored texts of images.</param>
    /// <param name="getProvenanceStore">Gets the provenance store, or null when there is none. It is asked only when a document has an entry.</param>
    /// <returns>The texts by the ids of their entries. An entry the store lacks, or cannot read, is missing.</returns>
    private static async Task<IReadOnlyDictionary<Guid, string>> ReadStoredDocumentTextsAsync(IEnumerable<FileAttachment> attachments, Func<Task<ProvenanceStoreClient?>> getProvenanceStore)
    {
        var provenanceIds = attachments.Select(attachment => attachment.ProvenanceId).OfType<Guid>().Distinct().ToList();
        if (provenanceIds.Count is 0)
            return new Dictionary<Guid, string>();

        try
        {
            if (await getProvenanceStore() is not { } store)
                return new Dictionary<Guid, string>();

            var entries = await store.GetEntriesAsync(provenanceIds, CancellationToken.None);
            return entries.ToDictionary(entry => entry.Key, entry => entry.Value.Content);
        }
        catch (Exception exception)
        {
            LOGGER.LogWarning(exception, "Failed to read the stored texts of the file attachments. Their files are read instead.");
            return new Dictionary<Guid, string>();
        }
    }

    /// <summary>
    /// Filters the stored texts of the attached documents for prompt injections once more.
    /// </summary>
    /// <remarks>
    /// The texts were filtered when they were read from their files. Filtering them again with every
    /// request applies the rules of today, as when every request read the files anew. All documents of
    /// the message go in one request to the runtime, and the user hears about them with the request.
    /// </remarks>
    /// <param name="storedTexts">The stored texts by the ids of their entries.</param>
    /// <param name="attachments">The attachments, which name the files of the texts.</param>
    /// <param name="getPromptInjectionGuard">Gets the prompt injection filter.</param>
    /// <param name="reportingScope">The request the texts are sent with.</param>
    /// <returns>The filtered texts by the ids of their entries.</returns>
    private static async Task<IReadOnlyDictionary<Guid, string>> FilterStoredTextsAsync(IReadOnlyDictionary<Guid, string> storedTexts, IReadOnlyList<FileAttachment> attachments, Func<PromptInjectionGuardService> getPromptInjectionGuard, PromptInjectionReportingScope? reportingScope)
    {
        if (storedTexts.Count is 0)
            return storedTexts;

        var filePaths = attachments
            .Where(attachment => attachment.ProvenanceId is not null)
            .GroupBy(attachment => attachment.ProvenanceId!.Value)
            .ToDictionary(group => group.Key, group => group.First().FilePath);

        var ids = storedTexts.Keys.ToList();
        var filteredTexts = await getPromptInjectionGuard().SanitizeAsync(ids.Select(id => new PromptInjectionText(storedTexts[id], PromptInjectionSource.ChatAttachment(filePaths[id]))).ToList(), reportingScope);
        return ids.Zip(filteredTexts).ToDictionary(pair => pair.First, pair => pair.Second);
    }

    /// <summary>
    /// Builds the text the AI gets for this message, with the content of its attached documents and what the request says about its attached images.
    /// </summary>
    /// <param name="reportingScope">The request this message is part of, which tells the user once about everything filtered out of its attachments, or null when the request has no attachments.</param>
    /// <param name="namesWereReported">Whether the user heard about the names of the attachments before, as for every message but the one the AI answers.</param>
    /// <returns>The text for the AI.</returns>
    public Task<string> PrepareTextContentForAI(PromptInjectionReportingScope? reportingScope, bool namesWereReported = false) => this.PrepareTextContentForAI(reportingScope, Program.RUST_SERVICE, () => ChatProvenance.GetStoreAsync(), () => Program.SERVICE_PROVIDER.GetRequiredService<PromptInjectionGuardService>(), namesWereReported);

    /// <summary>
    /// Builds the text the AI gets for this message, with the content of its attached documents and what the request says about its attached images.
    /// </summary>
    /// <remarks>
    /// A document stored at its first send comes from the provenance store, also when its file
    /// changed or is gone by now, see FileAttachment.ProvenanceId: the AI gets the same text with
    /// every request. Only a document without a stored text is read from the disk, as before. A stored
    /// text passes the prompt injection filter once more, see FilterStoredTextsAsync.<br/><br/>
    ///
    /// An image goes along as the text which AttachedImageService got for this request, already filtered. Without
    /// one, the AI learns that it does not know the image, see AttachedImageBlocks.<br/><br/>
    ///
    /// The names of the attachments pass the filter with every request, since the chat keeps them as they are.
    /// </remarks>
    /// <param name="reportingScope">The request this message is part of, which tells the user once about everything filtered out of its attachments, or null when the request has no attachments.</param>
    /// <param name="rustService">The runtime, which reads the documents without a stored text.</param>
    /// <param name="getProvenanceStore">Gets the provenance store, or null when there is none. It is asked only when a document has an entry.</param>
    /// <param name="getPromptInjectionGuard">Gets the prompt injection filter, which is asked only when the message has attachments.</param>
    /// <param name="namesWereReported">Whether the user heard about the names of the attachments before, as for every message but the one the AI answers.</param>
    /// <returns>The text for the AI.</returns>
    internal async Task<string> PrepareTextContentForAI(PromptInjectionReportingScope? reportingScope, RustService rustService, Func<Task<ProvenanceStoreClient?>> getProvenanceStore, Func<PromptInjectionGuardService> getPromptInjectionGuard, bool namesWereReported = false)
    {
        var sb = new StringBuilder();
        var attachmentWebAddresses = new HashSet<string>(StringComparer.Ordinal);
        sb.AppendLineLF(this.Text);

        if(this.FileAttachments.Count > 0)
        {
            var normalizedAttachments = this.FileAttachments
                .Select(attachment => attachment.Normalize())
                .ToList();

            var storedTexts = await FilterStoredTextsAsync(await ReadStoredDocumentTextsAsync(normalizedAttachments.Where(x => x.Type is FileAttachmentType.DOCUMENT), getProvenanceStore), normalizedAttachments, getPromptInjectionGuard, reportingScope);

            // Get the list of existing documents, those with a stored text included, whether their file is still there or not:
            var existingDocuments = normalizedAttachments.Where(x => x.Type is FileAttachmentType.DOCUMENT && (StoredTextOf(x) is not null || x.Exists)).ToList();

            //
            // Report missing files. We tell the user about them instead of only logging: on a
            // network drive, a file which is temporarily unreachable looks exactly like a deleted
            // one, and silently dropping it would let the AI answer without that document.
            //
            var missingDocuments = normalizedAttachments.Except(existingDocuments).Where(x => x.Type is FileAttachmentType.DOCUMENT).ToList();
            foreach (var missingDocument in missingDocuments)
            {
                LOGGER.LogWarning("File attachment no longer exists and will be skipped: '{MissingDocument}'.", missingDocument.FilePath);
                await MessageBus.INSTANCE.SendError(new(AppIcons.FILE_NOT_FOUND, string.Format(TB("The file '{0}' is currently not available and was not sent."), missingDocument.FileName)));
            }

            // Only proceed if there are existing, allowed documents:
            if (existingDocuments.Count > 0)
            {
                //
                // Pandoc is only needed for the few formats we convert with it. PDFs, text files,
                // spreadsheets, and presentations are read by the runtime itself, so a missing
                // Pandoc installation must not stop them.
                //
                var pandocIsUsable = true;
                if (existingDocuments.Any(document => StoredTextOf(document) is null && FileTypes.RequiresPandoc(document.FilePath)))
                {
                    var pandocState = await Pandoc.CheckAvailabilityAsync(rustService, showMessages: true, showSuccessMessage: false);
                    pandocIsUsable = pandocState is { IsAvailable: true, CheckWasSuccessful: true };

                    if (!pandocState.IsAvailable)
                        LOGGER.LogWarning("File attachments which need Pandoc could not be processed because Pandoc is not available.");
                    else if (!pandocState.CheckWasSuccessful)
                        LOGGER.LogWarning("File attachments which need Pandoc could not be processed because the Pandoc version check failed.");
                }

                //
                // The documents are read first, so we only announce attached files when at least
                // one of them could actually be read. Announcing files we then hand over as empty
                // blocks makes the AI answer about an empty document.
                //
                var readDocuments = new List<FileAttachment>(existingDocuments.Count);
                var contents = new List<string>(existingDocuments.Count);
                foreach(var document in existingDocuments)
                {
                    var content = StoredTextOf(document);
                    if (content is null)
                    {
                        if (document.IsForbidden)
                        {
                            LOGGER.LogWarning("File attachment '{FilePath}' has a forbidden file type and will be skipped.", document.FilePath);
                            continue;
                        }

                        if (!pandocIsUsable && FileTypes.RequiresPandoc(document.FilePath))
                        {
                            LOGGER.LogWarning("The file attachment '{FilePath}' needs Pandoc and will be skipped.", document.FilePath);
                            await MessageBus.INSTANCE.SendError(new(AppIcons.DOCUMENT, FileExtractionErrorCode.PANDOC_UNAVAILABLE.ToUserMessage(document.FileName)));
                            continue;
                        }

                        var extraction = await rustService.ReadArbitraryFileData(document.FilePath, int.MaxValue, reportingScope: reportingScope);
                        if (!extraction.HasUsableContent)
                        {
                            LOGGER.LogError("Reading the file attachment '{FilePath}' failed and it will not be sent: code={ErrorCode}, message='{ErrorMessage}'.", document.FilePath, extraction.ErrorCode, extraction.ErrorMessage);
                            await MessageBus.INSTANCE.SendError(new(AppIcons.DOCUMENT, extraction.ToUserMessage(document.FileName)));
                            continue;
                        }

                        await ReportIncompleteReadingAsync(document, extraction);
                        content = extraction.Content;
                    }

                    readDocuments.Add(document);
                    contents.Add(content);
                }

                if (readDocuments.Count > 0)
                {
                    sb.AppendLineLF();
                    sb.AppendLineLF("The following files are attached to this message:");

                    var descriptions = await getPromptInjectionGuard().SanitizeNamesAsync(readDocuments.ConvertAll(document => document.DescribeForAI()), reportingScope, namesWereReported);
                    foreach (var (description, content) in descriptions.Zip(contents))
                    {
                        sb.AppendLineLF();
                        sb.AppendLineLF("---------------------------------------");
                        sb.AppendLineLF(description);
                        sb.AppendLineLF("File content:");
                        sb.AppendLineLF("````");
                        sb.AppendLineLF(content);
                        sb.AppendLineLF("````");
                        CollectWebAddresses(content);
                    }
                }

                var numImages = normalizedAttachments.Count(x => x is { IsImage: true, Exists: true });
                if (numImages > 0 && this.RuntimePreparedImages.Delivery is ImageDelivery.NATIVE)
                {
                    sb.AppendLineLF();
                    sb.AppendLineLF($"Additionally, there are {numImages} image file(s) attached to this message. ");
                    sb.AppendLineLF("Please consider them as part of the message content and use them to answer accordingly.");
                }
            }

            var images = this.AttachedImages;
            if (images.Count > 0 && this.RuntimePreparedImages.Delivery is ImageDelivery.NOT_PREPARED)
                LOGGER.LogError("A message with {ImageCount} attached images was sent although nobody prepared them for the request. The images stay out of it.", images.Count);

            if (AttachedImageBlocks.NamesForAI(images, this.RuntimePreparedImages) is { Count: > 0 } imageNames)
                AttachedImageBlocks.Append(sb, images, await getPromptInjectionGuard().SanitizeNamesAsync(imageNames, reportingScope, namesWereReported), this.RuntimePreparedImages);

            // Only the descriptions, never the answers, see AttachedImageText:
            foreach (var imageText in this.RuntimePreparedImages.Texts.Values)
                CollectWebAddresses(imageText.Description);

            string? StoredTextOf(FileAttachment document) => document.ProvenanceId is { } provenanceId ? storedTexts.GetValueOrDefault(provenanceId) : null;
        }

        this.RuntimeAttachmentWebAddresses = attachmentWebAddresses;
        return sb.ToString();

        void CollectWebAddresses(string content)
        {
            foreach (var address in WebAddresses.Find(content))
                if (WebAddresses.TryCreateRequestKey(address, out var requestKey))
                    attachmentWebAddresses.Add(requestKey);
        }
    }
    
    /// <summary>
    /// The text content.
    /// </summary>
    public string Text { get; set; } = string.Empty;
}