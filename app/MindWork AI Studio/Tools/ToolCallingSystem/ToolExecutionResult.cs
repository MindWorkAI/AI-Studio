using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Chat.Charts;
using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.RAG;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What one call of a tool returns.
/// </summary>
/// <remarks>
/// ToolResultHostFilter.FilterAsync builds a new result from a filtered one and copies every
/// property by name. A new property has to be copied there as well, or a tool whose result the host
/// filters loses it, see ToolResultFiltering.BY_HOST. It leaves out two on purpose: Attachments, since
/// their text would reach the model without passing the filter, and LoadedToolIds, since only a tool
/// of AI Studio loads others.
/// </remarks>
public sealed class ToolExecutionResult
{
    /// <summary>
    /// How a JSON result is written for the model.
    /// </summary>
    /// <remarks>
    /// The result goes into the request as a string, and the request is serialized once more on its
    /// way to the provider, so the model reads whatever this escapes as the escape itself. The
    /// default encoder escapes every character outside ASCII and those HTML treats specially, for
    /// JSON embedded in a web page, which this never is: a German document would reach the model
    /// with every umlaut as six characters. The relaxed encoder escapes only what JSON requires.
    /// </remarks>
    // Internal, so a tool which keeps its result within a budget measures exactly what the model gets:
    internal static readonly JsonSerializerOptions MODEL_CONTENT_OPTIONS = new JsonSerializerOptions
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = ToolExecutionResultJsonContext.Default,
    }.AsReadOnly();

    public string? TextContent { get; init; }

    public JsonNode? JsonContent { get; init; }

    public IReadOnlyList<Source> Sources { get; init; } = [];

    /// <summary>
    /// The passages of the sources, exactly as the model reads them in this result.
    /// </summary>
    /// <remarks>
    /// The result itself is not stored with the chat, see ToolInvocationTrace.Result. The passages
    /// are, so the user can still read what the answer rests on after the chat was reloaded. A
    /// passage belongs to one of the Sources, see SourcePassageExtensions.GetPassagesOf.
    /// </remarks>
    public IReadOnlyList<SourcePassage> Passages { get; init; } = [];

    /// <summary>
    /// A chart which the user sees in the answer, at the place where the model called the tool.
    /// </summary>
    /// <remarks>
    /// Only for the chat view; the model reads the content of the result as usual. The spec passed
    /// ChatChartValidator, see RenderChartTool.
    /// </remarks>
    public ChatChartSpec? Chart { get; init; }

    public ConfidenceLevel RequiredProviderConfidence { get; init; } = ConfidenceLevel.NONE;

    /// <summary>
    /// The data security the chat has to keep from now on, because of what this result brings in.
    /// </summary>
    /// <remarks>
    /// The other axis next to RequiredProviderConfidence. A data source which may only be used with
    /// self-hosted providers says so here, and the chat then refuses every other provider from now
    /// on, see ChatThread.RequireDataSecurity. Left at NOT_SPECIFIED, the result says nothing about
    /// it, and the chat stays as it was.
    /// </remarks>
    public DataSourceSecurity RequiredDataSecurity { get; init; } = DataSourceSecurity.NOT_SPECIFIED;

    /// <summary>
    /// Where the chat may still send data from now on, because of what this result brings in.
    /// </summary>
    /// <remarks>
    /// A tool which returns mail content sets the restriction of the mailbox it came from, and the
    /// strictest one when several mailboxes contributed. The chat then keeps it, see
    /// ChatThread.RequireOutboundDataRestriction. Left at NONE, the result says nothing about it,
    /// and the chat stays as it was.
    /// </remarks>
    public OutboundDataRequirement RequiredOutboundDataRestriction { get; init; } = OutboundDataRequirement.NONE;

    /// <summary>
    /// Whether the web addresses in this result count as given to the model, see ChatThread.IsWebAddressGivenToTheModel.
    /// </summary>
    /// <remarks>
    /// They do for what a tool found, such as a link in a mail. They do not for a text which another model wrote after
    /// it read something of the chat, such as the answer to a question about an image: that model could have put
    /// anything it read into an address, and reading that address would send it out.
    /// </remarks>
    public bool WebAddressesCountAsGiven { get; init; } = true;

    /// <summary>
    /// Further web addresses which count as given to the model, as request keys, see WebAddresses.CreateRequestKey.
    /// </summary>
    /// <remarks>
    /// For a tool which returns what another one found before, see ReadMaterialTool. Its text may hold addresses which a
    /// model wrote, so WebAddressesCountAsGiven is false, and these are the ones known to come from a tool.
    /// </remarks>
    public IReadOnlyCollection<string> WebAddressesFromTools { get; init; } = [];

    /// <summary>
    /// Files the chat keeps as attachments of the question the answer belongs to, such as a whole document.
    /// </summary>
    /// <remarks>
    /// Staged in the temporary folder of AI Studio, with their text in the provenance store, see ManagedAttachment.
    /// Until the answer ends, the result carries their text to the model; then the question gets them, however the
    /// answer ends, see ChatThread.AttachToQuestion. Only the job of a chat takes them, so a tool hands them over only
    /// in a chat. The result of such a call counts not against the budget of the tool results, see
    /// ToolCallOutcome.ResultBudgetCharacters.<br/><br/>
    /// The tool filters their text itself before it stores it. A tool whose result AI Studio filters hands over none:
    /// the executor drops them, see ToolResultFiltering.BY_HOST.
    /// </remarks>
    public IReadOnlyList<ManagedAttachment> Attachments { get; init; } = [];

    /// <summary>
    /// The files the call wrote onto the computer of the user, each with its state right after the call.
    /// </summary>
    /// <remarks>
    /// The trace of the call keeps them, and the answer lists them, see ToolInvocationTrace.WrittenFiles. They are for
    /// the user and for AI Studio: what the model needs to know, such as the path, the tool returns to it as well.
    /// </remarks>
    public IReadOnlyList<WrittenFile> WrittenFiles { get; init; } = [];

    /// <summary>
    /// The changes which the call made in mailboxes, by the ids under which the user can undo them.
    /// </summary>
    /// <remarks>
    /// The trace of the call keeps them, and the answer lists them, see ToolInvocationTrace.MailboxChangeIds. The journal
    /// holds the changes themselves, see MailboxChangeService.
    /// </remarks>
    public IReadOnlyList<Guid> MailboxChangeIds { get; init; } = [];

    /// <summary>
    /// What the call lets the model know of the files of the user, because it read or wrote them.
    /// </summary>
    /// <remarks>
    /// Kept only until the answer ends, see Tools.FileWriting.KnownFileContents. A tool which returns the content of a file
    /// says so here, unless it returns something else in its place, such as the transcript of a recording.
    /// </remarks>
    public IReadOnlyList<KnownFileContent> KnownFileContents { get; init; } = [];

    /// <summary>
    /// How many formulas of a table AI Studio computed for the call.
    /// </summary>
    /// <remarks>
    /// The trace of the call keeps the number, and the list of the tool calls shows it, see
    /// ToolInvocationTrace.ComputedFormulas.
    /// </remarks>
    public int ComputedFormulas { get; init; }

    /// <summary>
    /// The calculation results which the call stored with the chat, see ToolExecutionContext.CalculationResults, or which it
    /// shows to the user again, see ShowResultTool.
    /// </summary>
    /// <remarks>
    /// The answer keeps the references, so that later calls find the results by their IDs, see
    /// ContentText.StoredResults. A result which is missing here is lost, even though its file was written. The model
    /// learns the IDs only when the tool returns them to it as well.<br/><br/>
    ///
    /// The IDs are all the model needs to get at the values again. So a tool which computed with internal content states
    /// what that content demands with this result already, e.g., in RequiredProviderConfidence.
    /// </remarks>
    public IReadOnlyList<StoredCalculationResult> StoredResults { get; init; } = [];

    /// <summary>
    /// The tools the model gets to know with this result. Only Search Tools loads any, see ToolLoadingCalls.
    /// </summary>
    public IReadOnlyList<string> LoadedToolIds { get; init; } = [];

    public string ToModelContent()
    {
        if (this.JsonContent is not null)
            return this.JsonContent.ToJsonString(MODEL_CONTENT_OPTIONS);

        return this.TextContent ?? string.Empty;
    }
}