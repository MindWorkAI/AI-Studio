using System.Text.Json;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.MailboxChanges;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

/// <summary>
/// Moves mails into another folder of the same mailbox.
/// </summary>
/// <remarks>
/// It takes the mails which the model names, or all which meet the conditions of Search Mails. A mail in several
/// folders leaves only one of them, see MailChangePlan: the one the conditions name, or else the inbox.
/// </remarks>
public sealed class MoveMailsTool(SettingsManager settingsManager, MailboxRetrievalService retrievalService, MailboxChangeService changeService, ILogger<MoveMailsTool> logger) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MoveMailsTool).Namespace, nameof(MoveMailsTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(MoveMailsTool).Namespace, nameof(MoveMailsTool));

    public const string TARGET_FOLDER_ARGUMENT = "target_folder";

    /// <summary>
    /// What the tool does, before the mailboxes it offers in a request are listed.
    /// </summary>
    private const string DESCRIPTION = "Move mails into another folder of the same mailbox. Moves either the mails named in mail_ids, or every mail which meets the conditions, which are the same as those of search_mails. The user confirms the call and can undo it.";

    private readonly MailChangeRunner runner = new(settingsManager, retrievalService, changeService, logger);

    public string ImplementationKey => ToolSelectionRules.MOVE_MAILS_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.MOVE_MAILS_TOOL_ID,
        ImplementationKey = ToolSelectionRules.MOVE_MAILS_TOOL_ID,

        // Only a chat shows what changed, and lets the user undo it, see MailboxChangesList:
        VisibleIn = new ToolVisibilityDefinition { AllowedComponents = [Components.CHAT] },

        // No minimum confidence of its own: the collection states it, see MailboxChangeToolCollection.
        SystemPromptInstructions = """
                                   Use `move_mails` to move mails into another folder of the same mailbox when the user asks for it.
                                   - `folder` is a condition which picks the mails, `target_folder` is where they go. The target folder has to exist already, since you cannot create one. When you do not know its full path, look it up with `list_mail_folders` first, and when it is not found there, tell the user instead of choosing another folder. The trash and the junk folder are no targets, together with the folders inside them, and neither are folders which only show the mails of others, such as "All Mail".
                                   - A mail which lies in several folders leaves only one of them: the one the conditions name, or else the inbox.
                                   - A moved mail keeps its `mail_id`.
                                   """,
        Function = new()
        {
            Name = ToolSelectionRules.MOVE_MAILS_TOOL_ID,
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
        .RequiredString(TARGET_FOLDER_ARGUMENT, $"The full path of the folder to move the mails into, exactly as list_mail_folders or a result of search_mails shows it, such as 'Archive/2026'. At most {MailToolArguments.MAX_FOLDER_CHARACTERS} characters.")
        .AddMailIds()
        .OptionalStringArray(MailToolArguments.MAILBOX_IDS_ARGUMENT, $"The ID of the one mailbox to move mails in, out of those listed in the description of this tool. Required with conditions when there are several mailboxes. Can be left out with {MailChangeArguments.MAIL_IDS_ARGUMENT}.", mailboxIds)
        .AddMailConditions()
        .Build();

    public string Icon => AppIcons.MOVE_MAILS;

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

    public string GetDisplayName() => TB("Move Mails");

    public string GetDescription() => TA("Lets the AI move mails into another folder of the same mailbox.");

    public Task<ToolConfigurationState?> ValidateConfigurationAsync(ToolDefinition definition, IReadOnlyDictionary<string, string> settingsValues, CancellationToken token = default) =>
        Task.FromResult(MailToolConfiguration.GetState(settingsManager));

    public async ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default) =>
        await this.runner.DescribeAsync(ReadRequest(arguments, this.runner.GetChangeableMailboxes(context.ProviderConfidence), context.TimeZone), context, token);

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default) =>
        await this.runner.RunAsync(ReadRequest(arguments, this.runner.GetChangeableMailboxes(context.ProviderConfidence), TimeZoneInfo.Local), context, TimeZoneInfo.Local, token);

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
        var targetFolder = ToolArgumentReader.ReadRequiredLine(arguments, TARGET_FOLDER_ARGUMENT, MailToolArguments.MAX_FOLDER_CHARACTERS);
        var mailIds = MailChangeArguments.ReadMailIds(arguments);
        var conditions = MailChangeArguments.ReadConditions(arguments, mailIds, timeZone);
        var requestedIds = ToolArgumentReader.ReadOptionalChoices(arguments, MailToolArguments.MAILBOX_IDS_ARGUMENT, offeredMailboxes.Select(mailbox => mailbox.Id).ToList(), $"only with '{MailChangeArguments.MAIL_IDS_ARGUMENT}'");
        var mailboxes = requestedIds is null ? offeredMailboxes : offeredMailboxes.Where(mailbox => requestedIds.Contains(mailbox.Id, StringComparer.Ordinal)).ToList();

        // Every mailbox has folders of its own, so the same path stands for several folders:
        if (mailIds is null && mailboxes.Count > 1)
            throw new ArgumentException($"Argument '{MailToolArguments.MAILBOX_IDS_ARGUMENT}' must name exactly one mailbox when conditions pick the mails, but the call is about {mailboxes.Count}. The target folder belongs to one mailbox.");

        return new(mailboxes, mailIds, conditions) { TargetFolder = targetFolder };
    }
}