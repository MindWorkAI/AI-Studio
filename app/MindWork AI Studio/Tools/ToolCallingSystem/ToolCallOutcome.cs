using AIStudio.Chat;
using AIStudio.Chat.Charts;
using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.RAG;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What one tool call leaves behind: the text for the model, the trace for the user, and what the
/// chat has to keep from now on.
/// </summary>
/// <remarks>
/// A call which was invalid, blocked or failed brought nothing in. It demands nothing of the chat
/// and contributes no sources, which is what the defaults say.
/// </remarks>
/// <param name="Content">What the model reads as the result of the call.</param>
/// <param name="Trace">What the user sees of the call.</param>
public sealed record ToolCallOutcome(string Content, ToolInvocationTrace Trace)
{
    /// <summary>
    /// The confidence every provider which continues the chat has to meet, see ChatThread.RequireProviderConfidence.
    /// </summary>
    public ConfidenceLevel RequiredProviderConfidence { get; init; } = ConfidenceLevel.NONE;

    /// <summary>
    /// The data security the chat has to keep, see ChatThread.RequireDataSecurity.
    /// </summary>
    public DataSourceSecurity RequiredDataSecurity { get; init; } = DataSourceSecurity.NOT_SPECIFIED;

    /// <summary>
    /// Where the chat may still send data, see ChatThread.RequireOutboundDataRestriction.
    /// </summary>
    public OutboundDataRequirement RequiredOutboundDataRestriction { get; init; } = OutboundDataRequirement.NONE;

    /// <summary>
    /// The sources the result contributes to the answer.
    /// </summary>
    public IReadOnlyList<Source> Sources { get; init; } = [];

    /// <summary>
    /// The passages of the sources, as the model received them in the result.
    /// </summary>
    public IReadOnlyList<SourcePassage> Passages { get; init; } = [];

    /// <summary>
    /// The chart the user sees in the answer at the place of the call, see ToolExecutionResult.Chart.
    /// </summary>
    public ChatChartSpec? Chart { get; init; }

    /// <summary>
    /// The web addresses in the result, as request keys, except those the model wrote into the call.
    /// </summary>
    /// <remarks>
    /// A chat restricted by a mailbox may read the web pages whose addresses a tool returned, see
    /// ChatThread.IsWebAddressGivenToTheModel. A tool which repeats its arguments would otherwise
    /// turn any address the model makes up into one a tool returned: Semantic Search, for one,
    /// returns its query. Found where the arguments are still at hand in full, because the trace
    /// hides the sensitive ones. Empty for a result whose addresses count as written by a model, see
    /// ToolExecutionResult.WebAddressesCountAsGiven.
    /// </remarks>
    public IReadOnlyCollection<string> ReturnedWebAddresses { get; init; } = [];

    /// <summary>
    /// The files the question of the answer gets once the answer ends, see ToolExecutionResult.Attachments.
    /// </summary>
    public IReadOnlyList<ManagedAttachment> Attachments { get; init; } = [];

    /// <summary>
    /// What the model knows of the files of the user once it read the result, see ToolExecutionResult.KnownFileContents.
    /// </summary>
    public IReadOnlyList<KnownFileContent> KnownFileContents { get; init; } = [];

    /// <summary>
    /// The calculation results which the answer keeps from now on, see ToolExecutionResult.StoredResults.
    /// </summary>
    public IReadOnlyList<StoredCalculationResult> StoredResults { get; init; } = [];

    /// <summary>
    /// The tools the model gets to know with the result, see ToolExecutionResult.LoadedToolIds.
    /// </summary>
    public IReadOnlyList<string> LoadedToolIds { get; init; } = [];

    /// <summary>
    /// The ID under which the whole result is stored while the model reads only its beginning, or null when the model gets all of it, see IToolResultOffloader.
    /// </summary>
    public string? OffloadId { get; init; }

    /// <summary>
    /// How many characters of the result count against ToolSelectionRules.MAX_TOOL_RESULT_CHARACTERS.
    /// </summary>
    /// <remarks>
    /// None for a result which brings a whole document the chat attaches: the tool measured it against the room left
    /// in the context window, see ContextWindowRoom, and the model may still call other tools afterward. A result
    /// which the tool cut to its own limit counts in full.
    /// </remarks>
    public long ResultBudgetCharacters => this.Attachments.Count > 0 ? 0 : this.Content.Length;
}