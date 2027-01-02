using System.Text.Json;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.MailboxChanges;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

/// <summary>
/// Marks mails as read or unread, and flags them or removes their flag.
/// </summary>
/// <remarks>
/// It takes the mails which the model names, or all which meet the conditions of Search Mails. The conditions already
/// know is_unread and is_flagged, so what the mails become has names of its own.
/// </remarks>
public sealed class MarkMailsTool(SettingsManager settingsManager, MailboxRetrievalService retrievalService, MailboxChangeService changeService, ILogger<MarkMailsTool> logger) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MarkMailsTool).Namespace, nameof(MarkMailsTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(MarkMailsTool).Namespace, nameof(MarkMailsTool));

    public const string SET_READ_ARGUMENT = "set_read";
    public const string SET_FLAGGED_ARGUMENT = "set_flagged";

    private const string TOOL_ACTION = "mark mails in";

    /// <summary>
    /// What the tool does, before the mailboxes it offers in a request are listed.
    /// </summary>
    private const string DESCRIPTION = "Mark mails in the mailboxes of the user as read or unread, or flag them or remove their flag. Changes either the mails named in mail_ids, or every mail which meets the conditions, which are the same as those of search_mails. The user confirms the call and can undo it.";

    private readonly MailChangeRunner runner = new(settingsManager, changeService, logger);

    public string ImplementationKey => ToolSelectionRules.MARK_MAILS_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.MARK_MAILS_TOOL_ID,
        ImplementationKey = ToolSelectionRules.MARK_MAILS_TOOL_ID,

        // Only a chat and the agent team show what changed, and let the user undo it, see MailboxChangesList:
        VisibleIn = new ToolVisibilityDefinition { AllowedComponents = [Components.CHAT, Components.AGENT_MODE] },

        // No minimum confidence of its own: the collection states it, see MailboxChangeToolCollection.
        SystemPromptInstructions = """
                                   Use `mark_mails` to mark mails as read or unread, or to flag them, when the user asks for it.
                                   - `set_read` and `set_flagged` say what the mails become. `is_unread` and `is_flagged` are conditions which pick the mails: `is_unread` true with `set_read` true marks the unread mails as read.
                                   - A mail which lies in several folders is marked in all of them.
                                   """,
        Function = new()
        {
            Name = ToolSelectionRules.MARK_MAILS_TOOL_ID,
            DescriptionForLLM = DESCRIPTION,
            Parameters = BuildParameters(),
        },
    };

    /// <summary>
    /// Describes the mailboxes this provider may read, and offers exactly those.
    /// </summary>
    public ValueTask<ToolFunctionDefinition?> ResolveFunctionAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default)
    {
        var mailboxes = retrievalService.GetReadableMailboxes(context.ProviderConfidence);
        return ValueTask.FromResult(mailboxes.Count is 0 ? null : definition.Function with
        {
            DescriptionForLLM = MailChangeArguments.DescribeMailboxes(DESCRIPTION, mailboxes),
            Parameters = BuildParameters([..mailboxes.Select(mailbox => mailbox.Id)]),
        });
    }

    /// <param name="mailboxIds">The IDs the model may pass, or none while no mailboxes are known.</param>
    private static JsonElement BuildParameters(params string[] mailboxIds) => ToolParameterSchemaBuilder.Create()
        .OptionalBoolean(SET_READ_ARGUMENT, $"What the mails become: true marks them as read, false as unread. Leave it out to keep that as it is. At least one of {SET_READ_ARGUMENT} and {SET_FLAGGED_ARGUMENT} is required.")
        .OptionalBoolean(SET_FLAGGED_ARGUMENT, "What the mails become: true flags them, false removes their flag. Leave it out to keep that as it is.")
        .AddMailIds()
        .AddMailConditions(TOOL_ACTION, mailboxIds)
        .Build();

    public string Icon => AppIcons.MARK_MAILS;

    // Only while both previews are switched on, the one for local RAG and the one for mailboxes:
    public bool IsAvailable => retrievalService.AreMailboxesEnabled;

    // The result holds nothing which others wrote, see MailChangeResults:
    public ToolResultFiltering ResultFiltering => ToolResultFiltering.NONE;

    // Only the mail server of the mailbox learns what changes:
    public ToolOutboundData OutboundData => ToolOutboundData.CONFIGURED_SERVICE;

    // The arguments stay visible in the tool log, and never reach the application log:
    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    /// <inheritdoc />
    /// <remarks>
    /// The user can undo every change, so the tool may be allowed for a whole chat, unlike one which deletes something for good.
    /// </remarks>
    public ToolApprovalRequirement ApprovalRequirement => ToolApprovalRequirement.ALWAYS;

    public string GetDisplayName() => TB("Mark Mails");

    public string GetDescription() => TA("Lets the AI mark mails in your mailboxes as read or unread, and flag them or remove their flag.");

    public Task<ToolConfigurationState?> ValidateConfigurationAsync(ToolDefinition definition, IReadOnlyDictionary<string, string> settingsValues, CancellationToken token = default) =>
        Task.FromResult(MailToolConfiguration.GetState(settingsManager));

    public async ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default) =>
        await this.runner.DescribeAsync(ReadRequest(arguments, MailChangeRunner.GetChangeableMailboxes(retrievalService, context.ProviderConfidence), context.TimeZone), context, token);

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default) =>
        await this.runner.RunAsync(ReadRequest(arguments, MailChangeRunner.GetChangeableMailboxes(retrievalService, context.ProviderConfidence), TimeZoneInfo.Local), context, TimeZoneInfo.Local, token);

    /// <summary>
    /// Reads what the model asked for, and refuses what does not fit the mailboxes offered.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="offeredMailboxes">The mailboxes the model may change, in the order they are offered.</param>
    /// <param name="timeZone">The time zone of the user.</param>
    /// <returns>The call.</returns>
    /// <exception cref="ArgumentException">An argument is wrong, with a message for the model to correct it by.</exception>
    internal static MailChangeCall ReadRequest(JsonElement arguments, IReadOnlyList<DataSourceMailbox> offeredMailboxes, TimeZoneInfo timeZone)
    {
        var setRead = ToolArgumentReader.ReadOptionalBoolean(arguments, SET_READ_ARGUMENT, "to keep the mails read or unread as they are");
        var setFlagged = ToolArgumentReader.ReadOptionalBoolean(arguments, SET_FLAGGED_ARGUMENT, "to keep the flags of the mails as they are");
        if (setRead is null && setFlagged is null)
            throw new ArgumentException($"At least one of the arguments '{SET_READ_ARGUMENT}' and '{SET_FLAGGED_ARGUMENT}' is required, but both were left out. '{MailToolArguments.IS_UNREAD_ARGUMENT}' and '{MailToolArguments.IS_FLAGGED_ARGUMENT}' only pick mails.");

        var mailboxes = MailToolArguments.ReadMailboxes(arguments, offeredMailboxes, TOOL_ACTION);
        var mailIds = MailChangeArguments.ReadMailIds(arguments);
        return new(mailboxes, mailIds, MailChangeArguments.ReadConditions(arguments, mailIds, timeZone)) { SetRead = setRead, SetFlagged = setFlagged };
    }
}