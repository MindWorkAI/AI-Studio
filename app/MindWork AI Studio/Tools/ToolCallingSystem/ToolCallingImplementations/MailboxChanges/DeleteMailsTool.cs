using System.Text.Json;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.MailboxChanges;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

/// <summary>
/// Deletes mails, i.e., moves them into the folder for deleted mails of their mailbox, see MailDeletionFolder.
/// </summary>
/// <remarks>
/// It takes the mails which the model names, or all which meet the conditions of Search Mails. A mail in several
/// folders leaves all of them, unless the conditions name one, see MailChangePlan. Which folder takes the mails is up to
/// the settings of the mailbox, so the tool has no argument for it.
/// </remarks>
public sealed class DeleteMailsTool(SettingsManager settingsManager, MailboxRetrievalService retrievalService, MailboxChangeService changeService, ILogger<DeleteMailsTool> logger) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(DeleteMailsTool).Namespace, nameof(DeleteMailsTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(DeleteMailsTool).Namespace, nameof(DeleteMailsTool));

    /// <summary>
    /// What the tool does, before the mailboxes it offers in a request are listed.
    /// </summary>
    private const string DESCRIPTION = "Delete mails of a mailbox. They go into the folder for deleted mails of that mailbox, and nothing is removed for good. Deletes either the mails named in mail_ids, or every mail which meets the conditions, which are the same as those of search_mails. The user confirms every call and can undo it.";

    private readonly MailChangeRunner runner = new(settingsManager, changeService, logger);

    public string ImplementationKey => ToolSelectionRules.DELETE_MAILS_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.DELETE_MAILS_TOOL_ID,
        ImplementationKey = ToolSelectionRules.DELETE_MAILS_TOOL_ID,

        // Only a chat shows what changed, and lets the user undo it, see MailboxChangesList:
        VisibleIn = new ToolVisibilityDefinition { AllowedComponents = [Components.CHAT] },

        // No minimum confidence of its own: the collection states it, see MailboxChangeToolCollection.
        SystemPromptInstructions = """
                                   Use `delete_mails` to delete mails when the user asks for it.
                                   - Deleting moves the mails into the folder for deleted mails, `deletion_folder` in the result, which the user can choose in the settings of the mailbox. Afterward, none of your tools finds them any more. You cannot delete mails for good, and you cannot empty that folder or the trash.
                                   - Without a folder among the conditions, a mail leaves every folder it lies in. With one, it leaves only that folder, and `issues` tells how many of the mails still lie elsewhere.
                                   - Every call asks the user, so delete with one call what belongs together.
                                   """,
        Function = new()
        {
            Name = ToolSelectionRules.DELETE_MAILS_TOOL_ID,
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
        .AddMailIds()
        .AddSingleMailbox("delete mails of", mailboxIds)
        .AddMailConditions()
        .Build();

    public string Icon => AppIcons.DELETE_MAILS;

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
    /// The user can undo it, but may not notice in time: nobody misses a mail which is gone. So the user sees which mails go,
    /// each time, and a thread which nobody sees can never delete any.
    /// </remarks>
    public ToolApprovalRequirement ApprovalRequirement => ToolApprovalRequirement.EVERY_CALL;

    public string GetDisplayName() => TB("Delete Mails");

    public string GetDescription() => TA("Lets the AI delete mails. AI Studio moves them into a folder for deleted mails, which you choose in the settings of the mailbox, and never removes them for good.");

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
        var mailIds = MailChangeArguments.ReadMailIds(arguments);
        var conditions = MailChangeArguments.ReadConditions(arguments, mailIds, timeZone);
        var mailboxes = MailChangeArguments.ReadSingleMailbox(arguments, mailIds, offeredMailboxes, "Each mailbox has a folder for deleted mails of its own.");
        return new(mailboxes, mailIds, conditions) { IsDeletion = true };
    }
}