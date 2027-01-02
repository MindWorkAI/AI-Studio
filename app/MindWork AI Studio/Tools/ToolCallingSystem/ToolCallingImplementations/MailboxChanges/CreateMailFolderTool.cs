using System.Text.Json;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.MailboxChanges;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

/// <summary>
/// Creates a folder in a mailbox.
/// </summary>
/// <remarks>
/// One folder per call, so that the confirmation shows each of them. AI Studio never deletes a folder, so there is no undo:
/// by then, the folder may hold mails which would go along with it.
/// </remarks>
public sealed class CreateMailFolderTool(SettingsManager settingsManager, MailboxRetrievalService retrievalService, MailboxChangeService changeService, MailboxFolderService folderService, ILogger<CreateMailFolderTool> logger) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(CreateMailFolderTool).Namespace, nameof(CreateMailFolderTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(CreateMailFolderTool).Namespace, nameof(CreateMailFolderTool));

    public const string NAME_ARGUMENT = "name";

    public const string PARENT_FOLDER_ARGUMENT = "parent_folder";

    /// <summary>
    /// What the tool does, before the mailboxes it offers in a request are listed.
    /// </summary>
    private const string DESCRIPTION = "Create a new folder in a mailbox, either at the top level or inside another one. Returns its full path. The user confirms the call. Nobody can undo it in AI Studio.";

    private readonly MailFolderRunner runner = new(settingsManager, changeService, folderService, logger);

    public string ImplementationKey => ToolSelectionRules.CREATE_MAIL_FOLDER_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.CREATE_MAIL_FOLDER_TOOL_ID,
        ImplementationKey = ToolSelectionRules.CREATE_MAIL_FOLDER_TOOL_ID,

        // The tools which change mailboxes go together, and only a chat and the agent team let the user undo what the other ones do:
        VisibleIn = new ToolVisibilityDefinition { AllowedComponents = [Components.CHAT, Components.AGENT_MODE] },

        // No minimum confidence of its own: the collection states it, see MailboxChangeToolCollection.
        SystemPromptInstructions = """
                                   Use `create_mail_folder` to create a folder in a mailbox when the user asks for it, or agrees to it, e.g., to sort mails into it.
                                   - Look with `list_mail_folders` first whether the mailbox has such a folder already, and where similar ones lie.
                                   - `name` is the name of the folder alone, `parent_folder` the full path of the folder to create it in. Without `parent_folder`, the new folder goes to the top level of the mailbox, or into the folder to which the user limited the mailbox.
                                   - Each call creates one folder. For a folder inside a new one, create the outer one first.
                                   - `folder` in the result is the full path of the new folder, which the other mail tools need, e.g., as `target_folder` of `move_mails`.
                                   - No folder can be created inside the trash, the junk folder, or the folder for deleted mails.
                                   """,
        Function = new()
        {
            Name = ToolSelectionRules.CREATE_MAIL_FOLDER_TOOL_ID,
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
        .AddFolderName(NAME_ARGUMENT, "The name of the new folder")
        .OptionalString(PARENT_FOLDER_ARGUMENT, $"Optional full path of the folder to create the new one in, exactly as list_mail_folders shows it, such as 'Archive/2026'. At most {MailToolArguments.MAX_FOLDER_CHARACTERS} characters. Leave it out for the top level of the mailbox.")
        .AddFolderMailbox(mailboxIds)
        .Build();

    public string Icon => AppIcons.CREATE_MAIL_FOLDER;

    // Only while both previews are switched on, the one for local RAG and the one for mailboxes:
    public bool IsAvailable => retrievalService.AreMailboxesEnabled;

    // The result holds nothing which others wrote, see MailFolderResults:
    public ToolResultFiltering ResultFiltering => ToolResultFiltering.NONE;

    // Only the mail server of the mailbox learns what changes:
    public ToolOutboundData OutboundData => ToolOutboundData.CONFIGURED_SERVICE;

    // The arguments stay visible in the tool log, and never reach the application log:
    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    /// <inheritdoc />
    /// <remarks>
    /// The user cannot undo it in AI Studio, but an additional folder changes nothing which was there before. So the tool may be
    /// allowed for a whole chat, e.g., to set up several folders at once.
    /// </remarks>
    public ToolApprovalRequirement ApprovalRequirement => ToolApprovalRequirement.ALWAYS;

    public string GetDisplayName() => TB("Create Mail Folder");

    public string GetDescription() => TA("Lets the AI create folders in your mailboxes, e.g., to sort mails into them.");

    public Task<ToolConfigurationState?> ValidateConfigurationAsync(ToolDefinition definition, IReadOnlyDictionary<string, string> settingsValues, CancellationToken token = default) =>
        Task.FromResult(MailToolConfiguration.GetState(settingsManager));

    public async ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default) =>
        await this.runner.DescribeAsync(ReadRequest(arguments, MailChangeRunner.GetChangeableMailboxes(retrievalService, context.ProviderConfidence)), token);

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default) =>
        await this.runner.RunAsync(ReadRequest(arguments, MailChangeRunner.GetChangeableMailboxes(retrievalService, context.ProviderConfidence)), context, token);

    /// <summary>
    /// Reads what the model asked for, and refuses what does not fit the mailboxes offered.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="offeredMailboxes">The mailboxes the model may change, in the order they are offered.</param>
    /// <returns>The call.</returns>
    /// <exception cref="ArgumentException">An argument is wrong, with a message for the model to correct it by.</exception>
    internal static MailFolderCall ReadRequest(JsonElement arguments, IReadOnlyList<DataSourceMailbox> offeredMailboxes)
    {
        var name = MailFolderArguments.ReadFolderName(arguments, NAME_ARGUMENT, $"To create the folder inside another one, pass the full path of that one in '{PARENT_FOLDER_ARGUMENT}'.");
        var parentFolder = ToolArgumentReader.ReadOptionalLine(arguments, PARENT_FOLDER_ARGUMENT, MailToolArguments.MAX_FOLDER_CHARACTERS, "for the top level of the mailbox");
        return new(MailFolderArguments.ReadMailbox(arguments, offeredMailboxes), parentFolder, name, false);
    }
}