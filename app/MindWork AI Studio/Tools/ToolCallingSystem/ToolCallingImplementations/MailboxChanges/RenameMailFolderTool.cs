using System.Text.Json;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.MailboxChanges;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

/// <summary>
/// Gives a folder of a mailbox another name.
/// </summary>
/// <remarks>
/// The folder stays where it is. Moving it into another folder would be the same command for the mail server, but the tool
/// has no argument for it: a folder may end up where the user does not find it any more, such as inside the trash.
/// </remarks>
public sealed class RenameMailFolderTool(SettingsManager settingsManager, MailboxRetrievalService retrievalService, MailboxChangeService changeService, MailboxFolderService folderService, ILogger<RenameMailFolderTool> logger) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(RenameMailFolderTool).Namespace, nameof(RenameMailFolderTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(RenameMailFolderTool).Namespace, nameof(RenameMailFolderTool));

    public const string FOLDER_ARGUMENT = "folder";

    public const string NEW_NAME_ARGUMENT = "new_name";

    /// <summary>
    /// What the tool does, before the mailboxes it offers in a request are listed.
    /// </summary>
    private const string DESCRIPTION = "Give a folder of a mailbox another name. It stays where it is, with its mails and the folders inside it. Returns the full path it has afterward. The user confirms every call. Nobody can undo it in AI Studio.";

    private readonly MailFolderRunner runner = new(settingsManager, changeService, folderService, logger);

    public string ImplementationKey => ToolSelectionRules.RENAME_MAIL_FOLDER_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.RENAME_MAIL_FOLDER_TOOL_ID,
        ImplementationKey = ToolSelectionRules.RENAME_MAIL_FOLDER_TOOL_ID,

        // The tools which change mailboxes go together, and only a chat lets the user undo what the other ones do:
        VisibleIn = new ToolVisibilityDefinition { AllowedComponents = [Components.CHAT] },

        // No minimum confidence of its own: the collection states it, see MailboxChangeToolCollection.
        SystemPromptInstructions = """
                                   Use `rename_mail_folder` to give a folder of a mailbox another name when the user asks for it.
                                   - `folder` is the full path of the folder, `new_name` its new name alone. You cannot move a folder into another one.
                                   - When you do not know the full path, look it up with `list_mail_folders` first. When several folders match, ask the user which one is meant.
                                   - The inbox, the folders for sent mails and for drafts, the trash, and the folders which the settings of a mailbox name keep their names.
                                   - Afterward, the folder and the folders inside it have other paths. `folder` in the result is the new path. Look up the others again.
                                   - Rules on the mail server which sort mails into the folder may fail afterward, because they look for its old name. Tell the user to check them.
                                   """,
        Function = new()
        {
            Name = ToolSelectionRules.RENAME_MAIL_FOLDER_TOOL_ID,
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
        .RequiredString(FOLDER_ARGUMENT, $"The full path of the folder to rename, exactly as list_mail_folders shows it, such as 'Archive/2026'. At most {MailToolArguments.MAX_FOLDER_CHARACTERS} characters.")
        .AddFolderName(NEW_NAME_ARGUMENT, "The new name of the folder")
        .AddFolderMailbox(mailboxIds)
        .Build();

    public string Icon => AppIcons.RENAME_MAIL_FOLDER;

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
    /// AI Studio has no undo for it, and it may break what others rely on, such as the rules of the mail server. So the user
    /// sees every new name beforehand, and a thread which nobody sees can never rename a folder.
    /// </remarks>
    public ToolApprovalRequirement ApprovalRequirement => ToolApprovalRequirement.EVERY_CALL;

    public string GetDisplayName() => TB("Rename Mail Folder");

    public string GetDescription() => TA("Lets the AI rename folders in your mailboxes. The folders stay where they are, with all their mails.");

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
        var folder = ToolArgumentReader.ReadRequiredLine(arguments, FOLDER_ARGUMENT, MailToolArguments.MAX_FOLDER_CHARACTERS);
        var newName = MailFolderArguments.ReadFolderName(arguments, NEW_NAME_ARGUMENT, "The folder stays where it is, so leave out the path.");
        return new(MailFolderArguments.ReadMailbox(arguments, offeredMailboxes), folder, newName, true);
    }
}