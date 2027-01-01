using AIStudio.Settings;
using AIStudio.Tools.Mail;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services.MailboxChanges;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

/// <summary>
/// Describes and carries out the calls of Create Mail Folder and Rename Mail Folder.
/// </summary>
/// <remarks>
/// The index finds the folder which the model means, and the confirmation names it. The run keeps to that very folder, see
/// ConfirmedMailFolder. Whether it may change decides the mail server during the run, see MailboxFolderService: only the
/// server lists every folder, such as the trash.<br/><br/>
/// A refusal may reach the log. So none of them names a folder, not even one the model wrote.
/// </remarks>
/// <param name="settingsManager">The settings.</param>
/// <param name="changeService">Knows the folders of the index.</param>
/// <param name="folderService">Creates and renames the folders.</param>
/// <param name="logger">The log.</param>
internal sealed class MailFolderRunner(SettingsManager settingsManager, MailboxChangeService changeService, MailboxFolderService folderService, ILogger logger)
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MailFolderRunner).Namespace, nameof(MailFolderRunner));

    /// <summary>
    /// What servers separate the folders of a path by. The index does not know which of them its server uses.
    /// </summary>
    private static readonly char[] HIERARCHY_DELIMITERS = ['/', '.', '\\'];

    /// <summary>
    /// Says what a call would do, and keeps which folder that concerns.
    /// </summary>
    /// <param name="call">What the model asked for.</param>
    /// <param name="token">The cancellation token.</param>
    /// <exception cref="ArgumentException">The model named a folder which does not exist.</exception>
    /// <exception cref="ToolExecutionBlockedException">The folder keeps its name, or nobody can tell which folders there are.</exception>
    public async Task<ToolCallDescription> DescribeAsync(MailFolderCall call, CancellationToken token)
    {
        var folderPath = await this.FindFolderAsync(call, token);

        // Rename Mail Folder asks for every call, whatever the user allowed for the chat:
        var mayAllowForChat = settingsManager.ConfigurationData.Tools.AllowApprovingToolsForWholeChat && !call.IsRenaming;
        return new(MailFolderSentences.Describe(call, folderPath, mayAllowForChat)) { Scope = new ConfirmedMailFolder(call.Mailbox.Id, folderPath) };
    }

    /// <summary>
    /// Carries out a call.
    /// </summary>
    /// <param name="call">What the model asked for.</param>
    /// <param name="context">What the call runs with.</param>
    /// <param name="stopToken">Stops the call as long as nothing was sent to the mail server.</param>
    /// <exception cref="ArgumentException">The model named a folder which does not exist.</exception>
    /// <exception cref="ToolExecutionBlockedException">Nothing changed.</exception>
    public async Task<ToolExecutionResult> RunAsync(MailFolderCall call, ToolExecutionContext context, CancellationToken stopToken)
    {
        // Rename Mail Folder asks for every call, so this happens only when somebody runs it around the loop:
        if (call.IsRenaming && context.ConfirmedCall is null)
            throw new ToolExecutionBlockedException(TB("Folders get another name only after a confirmation, so nothing changed."));

        var folderPath = context.ConfirmedCall is { } confirmedCall ? GetConfirmedFolder(call, confirmedCall) : await this.FindFolderAsync(call, stopToken);
        var outcome = call.IsRenaming
            ? await folderService.RenameAsync(call.Mailbox.Id, folderPath, call.Name, stopToken)
            : await folderService.CreateAsync(call.Mailbox.Id, folderPath, call.Name, stopToken);

        logger.LogInformation(
            "Changing a mail folder finished. ToolCallId={ToolCallId}, Mailbox={MailboxId}, IsRenaming={IsRenaming}, Status={Status}, WasConfirmed={WasConfirmed}.",
            context.ToolCallId,
            call.Mailbox.Id,
            call.IsRenaming,
            outcome.Status,
            context.ConfirmedCall is not null);

        // With an open end, something may have changed, so the model gets a result which says so:
        if (outcome.Status is not (MailboxChangeStatus.DONE or MailboxChangeStatus.FOLDER_UNCERTAIN))
        {
            stopToken.ThrowIfCancellationRequested();
            throw new ToolExecutionBlockedException(MailboxChangeTexts.DescribeFailure(outcome.Status) ?? TB("The call was stopped, so nothing changed."));
        }

        // That a folder exists tells something about a mailbox as well:
        var requirements = MailToolResults.GetRequirements([call.Mailbox], context.MinimumProviderConfidence, settingsManager.ConfigurationData.MailboxSettings.MinimumOutboundDataRestriction);
        return new ToolExecutionResult
        {
            JsonContent = MailFolderResults.Describe(call, folderPath, outcome),
            RequiredProviderConfidence = requirements.Confidence,
            RequiredOutboundDataRestriction = requirements.OutboundData,
        };
    }

    /// <summary>
    /// The folder the user agreed to.
    /// </summary>
    /// <exception cref="ToolExecutionBlockedException">The confirmation named no folder, or one of another mailbox.</exception>
    private static string GetConfirmedFolder(MailFolderCall call, ProposedToolCall confirmedCall) =>
        confirmedCall.Description.Scope is ConfirmedMailFolder folder && folder.MailboxId == call.Mailbox.Id
            ? folder.FolderPath
            : throw new ToolExecutionBlockedException(TB("AI Studio could not find out beforehand which folder this is about, so nothing changed."));

    /// <summary>
    /// Finds the folder to rename, or the one in which to create another one, by the index alone.
    /// </summary>
    /// <param name="call">What the model asked for.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The full path of the folder, or empty for the top level of the mailbox.</returns>
    /// <exception cref="ArgumentException">The mailbox has no such folder.</exception>
    /// <exception cref="ToolExecutionBlockedException">The folder keeps its name, or the index cannot be read.</exception>
    private async Task<string> FindFolderAsync(MailFolderCall call, CancellationToken token)
    {
        if (call.FolderPath is null)
            return call.Mailbox.RootFolder;

        var coverage = await changeService.GetCoverageAsync(call.Mailbox, token)
                       ?? throw new ToolExecutionBlockedException(TB("The index of the mailboxes cannot be read right now, so nobody can tell which folders there are."));

        var changeableFolders = ChangeableMailFolders.FromIndex(coverage.Folders, call.Mailbox.RootFolder);
        var folders = coverage.Folders.Where(folder => changeableFolders.Find(folder.Path) is not null).ToList();
        var folderPaths = folders.SelectMany(folder => GetPathsDownTo(folder.Path, call.Mailbox.RootFolder)).Distinct(StringComparer.Ordinal).ToList();
        var folderPath = MailFolderArguments.FindFolder(folderPaths, call.FolderPath)
                         ?? throw new ArgumentException($"Argument '{(call.IsRenaming ? RenameMailFolderTool.FOLDER_ARGUMENT : CreateMailFolderTool.PARENT_FOLDER_ARGUMENT)}' names no folder of the mailbox in which AI Studio may change anything. {MailFolderArguments.WHERE_TO_FIND_FOLDERS}");

        // Nobody has to ask the user about a call which fails for sure. The server finds out about the folders inside this one:
        var keepsName = folderPath == call.Mailbox.RootFolder || folders.Any(folder => folder.Path == folderPath && (folder.SpecialUse is not MailFolderSpecialUse.NONE || folder.Path.Equals("INBOX", StringComparison.OrdinalIgnoreCase)));
        return call.IsRenaming && keepsName
            ? throw new ToolExecutionBlockedException(MailboxChangeTexts.DescribeFailure(MailboxChangeStatus.FOLDER_KEEPS_NAME)!)
            : folderPath;
    }

    /// <summary>
    /// The path of a folder, and those of the folders around it, up to the root folder.
    /// </summary>
    /// <remarks>
    /// A folder which only groups others holds no mails, so it is in no index. The user may want to rename it all the same, or
    /// to add a folder to the group. A dot may belong to a name as well, and then the server refuses the folder which it seems to end.
    /// </remarks>
    /// <param name="folderPath">The path of the folder.</param>
    /// <param name="rootFolder">The full name of the root folder, or empty for the whole mailbox.</param>
    private static IEnumerable<string> GetPathsDownTo(string folderPath, string rootFolder)
    {
        for (var index = folderPath.IndexOfAny(HIERARCHY_DELIMITERS, Math.Min(rootFolder.Length, folderPath.Length)); index >= 0; index = folderPath.IndexOfAny(HIERARCHY_DELIMITERS, index + 1))
            if (index > 0)
                yield return folderPath[..index];

        yield return folderPath;
    }
}