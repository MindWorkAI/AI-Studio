using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Security;

namespace AIStudio.Tools.ToolCallingSystem;

public sealed class ToolExecutionContext
{
    public required ToolDefinition Definition { get; init; }

    /// <summary>
    /// The chat the call was made in.
    /// </summary>
    /// <remarks>
    /// For a tool which works with what the chat was set up with, such as Semantic Search with the
    /// data sources the user picked for it. A tool reads it; what the chat has to keep because of
    /// the result goes back through the ToolExecutionResult instead.
    /// </remarks>
    public required ChatThread ChatThread { get; init; }

    /// <summary>
    /// The provider the call came from.
    /// </summary>
    /// <remarks>
    /// For a tool which checks more than the confidence of the provider, such as Semantic Search:
    /// before it searches, it asks again which data sources this provider may search, because
    /// rounds may have passed since they were offered.
    /// </remarks>
    public required IProvider Provider { get; init; }

    /// <summary>
    /// The settings of the provider and model the call came from, see IProvider.CreateSettingsProvider.
    /// </summary>
    /// <remarks>
    /// For a tool which measures its result against the context window of the model, see ContextWindowRoom.
    /// Settings.Provider.NONE when the caller does not know them, and the window then counts as unknown.
    /// </remarks>
    public AIStudio.Settings.Provider ProviderSettings { get; init; } = AIStudio.Settings.Provider.NONE;

    /// <summary>
    /// The tools offered in the request of the call, whose schemas take their share of the context window.
    /// </summary>
    public IReadOnlyList<ToolDefinition> OfferedToolDefinitions { get; init; } = [];

    /// <summary>
    /// The tools of the answer, for Search Tools, which finds the ones the model does not know yet.
    /// </summary>
    /// <remarks>
    /// A tool reads it only. Which tools the model gets to know goes back through ToolExecutionResult.LoadedToolIds.
    /// </remarks>
    public ToolOffer Offer { get; init; } = ToolOffer.EMPTY;

    /// <summary>
    /// What the model knows of the files of the user in this answer, because earlier calls read or wrote them.
    /// </summary>
    /// <remarks>
    /// For a tool which replaces a file. A tool reads it only; what its own call lets the model know goes back through
    /// ToolExecutionResult.KnownFileContents.
    /// </remarks>
    public KnownFileContents KnownFileContents { get; init; } = new();

    /// <summary>
    /// Where a tool stores calculation results and finds those of earlier calls; null where nothing outlives the answer.
    /// </summary>
    /// <remarks>
    /// Only the chats of the chat page have one, see ChatCalculationResults. A tool which stored a result hands over its
    /// reference in ToolExecutionResult.StoredResults.
    /// </remarks>
    public CalculationResultStore? CalculationResults { get; init; }

    public string ToolCallId { get; init; } = string.Empty;

    public required SettingsManager SettingsManager { get; init; }

    public required IReadOnlyDictionary<string, string> SettingsValues { get; init; }

    public ConfidenceLevel ProviderConfidence { get; init; } = ConfidenceLevel.UNKNOWN;

    /// <summary>
    /// The provider confidence the collection of the tool needs right now, see ToolRegistry.GetMinimumProviderConfidence.
    /// </summary>
    /// <remarks>
    /// Unlike the minimum of the definition, this is what the user or the organization chose. A tool whose
    /// content has no level of its own, as a data source or a mailbox has, raises the chat to this level once
    /// it brought content in. Otherwise, a less trusted provider would read that content later in the chat.
    /// </remarks>
    public ConfidenceLevel MinimumProviderConfidence { get; init; } = ConfidenceLevel.NONE;

    /// <summary>
    /// The requirement of the call when the user allowed it, see IToolImplementation.GetCallApprovalRequirementAsync.
    /// </summary>
    /// <remarks>
    /// For a tool which raises single calls: it checks again what the call would do and refuses to change or delete
    /// something unless this says EVERY_CALL. The user may have allowed the call as one which creates a new file, and
    /// somebody else created that file meanwhile. BY_MODE when nobody was asked.
    /// </remarks>
    public ToolApprovalRequirement ConfirmedRequirement { get; init; } = ToolApprovalRequirement.BY_MODE;

    /// <summary>
    /// The call as the user saw it when confirming it, or null when nobody was asked about this call.
    /// </summary>
    /// <remarks>
    /// For a tool whose arguments may fit more by now than the user was told, such as mails which arrived since: it keeps
    /// to the scope of the description, see ToolCallDescription.Scope. When the user was asked, but the scope is
    /// missing, the tool could not find out what the call would do, and the user allowed something they knew nothing about.
    /// Then the tool refuses the call. Null also when the user had allowed the tool for the rest of the chat.
    /// </remarks>
    public ProposedToolCall? ConfirmedCall { get; init; }

    /// <summary>
    /// The action of this call, which reports what the filter removes and lists it below the answer.
    /// </summary>
    /// <remarks>
    /// A tool which filters its result itself does so within this action: it hands the scope to
    /// PromptInjectionGuardService.SanitizeAsync, or begins its own action within it when it filters in
    /// several steps. What it filters without the scope is reported, but missing below the answer. Null
    /// when the tool does not run for an answer, such as in a test.
    /// </remarks>
    public PromptInjectionReportingScope? PromptInjectionScope { get; init; }

    /// <summary>
    /// Tells the user how far the call has got.
    /// </summary>
    /// <remarks>
    /// For a tool which may keep the user waiting for minutes, such as one which transcribes a recording. It may report as
    /// often as it likes, from any thread, and the model never sees any of it. Where nobody sees the call, nothing happens.
    /// </remarks>
    public Action<ToolProgress> ReportProgress { get; init; } = _ => { };
}