using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.MailboxChanges;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

/// <summary>
/// Describes and carries out the calls of Mark Mails, Move Mails, and Delete Mails.
/// </summary>
/// <remarks>
/// All of them find out in the same way which mails a call changes, once for the confirmation and once more for the run. In
/// between, mails may arrive which meet the conditions as well. The run leaves them alone: it changes only mails which
/// meet the conditions both times, so never more than the user agreed to, see ConfirmedMails.<br/><br/>
/// A refusal may reach the log. So none of them names a folder, an address, or a subject, not even one the model wrote.
/// </remarks>
/// <param name="settingsManager">The settings.</param>
/// <param name="retrievalService">Knows which mailboxes the provider of a chat may read. Only those can be changed.</param>
/// <param name="changeService">Changes the mails.</param>
/// <param name="logger">The log.</param>
internal sealed class MailChangeRunner(SettingsManager settingsManager, MailboxRetrievalService retrievalService, MailboxChangeService changeService, ILogger logger)
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MailChangeRunner).Namespace, nameof(MailChangeRunner));

    /// <summary>
    /// How many subjects the confirmation shows when conditions pick the mails. Mails which the model named one by one have nothing in common the user could judge by, so it shows all of them.
    /// </summary>
    private const int MAX_EXAMPLES = 5;

    /// <summary>
    /// The mailboxes a call may change, checked again.
    /// </summary>
    /// <remarks>
    /// Rounds may have passed since the mailboxes were offered. Meanwhile, the user may have lowered the confidence of a
    /// provider or removed a mailbox.
    /// </remarks>
    /// <param name="providerConfidence">The confidence of the provider the call came from.</param>
    /// <returns>The mailboxes, at least one.</returns>
    /// <exception cref="ToolExecutionBlockedException">No mailbox can be changed.</exception>
    public IReadOnlyList<DataSourceMailbox> GetChangeableMailboxes(ConfidenceLevel providerConfidence)
    {
        var mailboxes = retrievalService.GetReadableMailboxes(providerConfidence);
        return mailboxes.Count > 0 ? mailboxes : throw new ToolExecutionBlockedException(TB("No mailbox can be changed in this chat right now."));
    }

    /// <summary>
    /// Says what a call would do, and keeps which mails that are.
    /// </summary>
    /// <param name="call">What the model asked for.</param>
    /// <param name="context">What the call would run with.</param>
    /// <param name="token">The cancellation token.</param>
    /// <exception cref="ArgumentException">The model picked mails or a folder which do not exist.</exception>
    /// <exception cref="ToolExecutionBlockedException">The call would change nothing.</exception>
    public async Task<ToolCallDescription> DescribeAsync(MailChangeCall call, ToolCallDescriptionContext context, CancellationToken token)
    {
        var prepared = await this.PrepareAsync(call, context.ChatThread.ChatId, null, token);
        var subjects = await this.ReadSubjectsAsync(prepared, call.MailIds is null ? MAX_EXAMPLES : MailChangeArguments.MAX_MAIL_IDS, token);

        // Delete Mails asks for every call, whatever the user allowed for the chat:
        var mayAllowForChat = settingsManager.ConfigurationData.Tools.AllowApprovingToolsForWholeChat && !call.IsDeletion;
        return new(MailChangeSentences.Describe(call, prepared, subjects, mayAllowForChat, context.TimeZone))
        {
            Scope = new ConfirmedMails(prepared.Mailboxes.SelectMany(change => change.Request.MailIds).ToHashSet(StringComparer.Ordinal)),
        };
    }

    /// <summary>
    /// Carries out a call.
    /// </summary>
    /// <param name="call">What the model asked for.</param>
    /// <param name="context">What the call runs with.</param>
    /// <param name="timeZone">The time zone of the user.</param>
    /// <param name="stopToken">Stops the call after the current batch. When something changed until then, the call ends with a result.</param>
    /// <exception cref="ArgumentException">The model picked mails or a folder which do not exist.</exception>
    /// <exception cref="ToolExecutionBlockedException">Nothing changed.</exception>
    public async Task<ToolExecutionResult> RunAsync(MailChangeCall call, ToolExecutionContext context, TimeZoneInfo timeZone, CancellationToken stopToken)
    {
        var prepared = await this.PrepareAsync(call, context.ChatThread.ChatId, GetConfirmedMails(context), stopToken);

        // Delete Mails asks for every call, so this happens only when somebody runs it around the loop:
        if (call.IsDeletion && context.ConfirmedCall is null)
            throw new ToolExecutionBlockedException(TB("Mails get deleted only after a confirmation, so nothing changed."));
        var outcomes = await this.ChangeAsync(prepared, context.ReportProgress, stopToken);

        var changeIds = outcomes.Values.Select(outcome => outcome.ChangeId).OfType<Guid>().ToList();
        if (changeIds.Count is 0)
        {
            stopToken.ThrowIfCancellationRequested();

            // Nothing was sent to any server, and the reason is the whole result:
            var failures = outcomes.Values.Select(outcome => MailboxChangeTexts.DescribeFailure(outcome.Status)).ToList();
            if (failures.All(failure => failure is not null))
                throw new ToolExecutionBlockedException(string.Join(' ', failures.Distinct()));
        }

        logger.LogInformation(
            "Changing mails finished. ToolCallId={ToolCallId}, Mailboxes={MailboxCount}, Mails={MailCount}, Changed={ChangedCount}, Unconfirmed={UnconfirmedCount}, WasConfirmed={WasConfirmed}.",
            context.ToolCallId,
            outcomes.Count,
            prepared.MailCount,
            outcomes.Values.Sum(outcome => outcome.Count(MailChangeResult.CHANGED)),
            prepared.UnconfirmedCount,
            context.ConfirmedCall is not null);

        // How many mails of a sender or a folder there are tells something about a mailbox as well:
        var requirements = MailToolResults.GetRequirements(prepared.Mailboxes.Select(change => change.Mailbox), context.MinimumProviderConfidence, settingsManager.ConfigurationData.MailboxSettings.MinimumOutboundDataRestriction);
        return new ToolExecutionResult
        {
            JsonContent = MailChangeResults.Describe(call, prepared, outcomes, timeZone),
            MailboxChangeIds = changeIds,
            RequiredProviderConfidence = requirements.Confidence,
            RequiredOutboundDataRestriction = requirements.OutboundData,
        };
    }

    /// <summary>
    /// The mails the user agreed to, or null when nobody was asked, since the user had allowed the tool for the whole chat.
    /// </summary>
    /// <exception cref="ToolExecutionBlockedException">The user was asked, but did not learn which mails change.</exception>
    private static ConfirmedMails? GetConfirmedMails(ToolExecutionContext context)
    {
        if (context.ConfirmedCall is not { } confirmedCall)
            return null;

        return confirmedCall.Description.Scope as ConfirmedMails
               ?? throw new ToolExecutionBlockedException(TB("AI Studio could not find out beforehand which mails this changes, so nothing changed."));
    }

    /// <summary>
    /// Finds out which mails a call changes, by the index alone.
    /// </summary>
    /// <param name="call">What the model asked for.</param>
    /// <param name="chatId">The chat of the call, which can undo the change.</param>
    /// <param name="confirmed">The mails which may change, or null for any.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The mails, at least one.</returns>
    /// <exception cref="ArgumentException">The model picked mails or a folder which do not exist.</exception>
    /// <exception cref="ToolExecutionBlockedException">The call would change nothing.</exception>
    private async Task<PreparedMailChange> PrepareAsync(MailChangeCall call, Guid chatId, ConfirmedMails? confirmed, CancellationToken token)
    {
        var picks = new List<PickedMails>();
        foreach (var mailbox in call.Mailboxes)
            picks.Add(await this.PickAsync(mailbox, call, token));

        if (picks.All(pick => pick.FolderIsMissing))
            throw new ArgumentException($"Argument '{(call.Conditions.Folder is null ? MailToolArguments.SPECIAL_FOLDER_ARGUMENT : MailToolArguments.FOLDER_ARGUMENT)}' names no folder in the index of AI Studio. {WhereToFindFolders()}");

        // A folder belongs to one mailbox, so mails cannot move into it from another one:
        if ((call.IsDeletion || call.TargetFolder is not null) && picks.Count(pick => pick.MailIds.Count > 0) > 1)
            throw new ArgumentException($"The mails given in '{MailChangeArguments.MAIL_IDS_ARGUMENT}' lie in several mailboxes, but one call {(call.IsDeletion ? "deletes mails of" : "moves mails within")} one mailbox only.");

        // Nobody has to ask the user about a call which fails for sure:
        if (call.IsDeletion && picks.Any(pick => pick.MailIds.Count > 0 && MailDeletionFolder.IsChoiceMissing(pick.Mailbox, pick.Coverage.Folders)))
            throw new ToolExecutionBlockedException(MailboxChangeTexts.DescribeFailure(MailboxChangeStatus.DELETION_FOLDER_NOT_CHOSEN)!);

        var changes = new List<PreparedMailboxChange>();
        var unconfirmedCount = 0;
        foreach (var pick in picks)
        {
            var request = new MailboxChangeRequest(chatId, pick.Mailbox.Id, GetAction(call, pick), pick.MailIds, pick.SourceFolderPaths);
            var preview = await changeService.PreviewAsync(pick.Mailbox, request, token) ?? throw IndexNotReadable();
            var mailIds = confirmed is null ? preview.ChangeableMailIds : preview.ChangeableMailIds.Where(confirmed.MailIds.Contains).ToList();
            unconfirmedCount += preview.ChangeableMailIds.Count - mailIds.Count;
            changes.Add(new(pick.Mailbox, pick.Coverage, request with { MailIds = mailIds }, preview, pick.FolderIsMissing));
        }

        var foundMailIds = picks.SelectMany(pick => pick.MailIds).ToHashSet(StringComparer.Ordinal);
        var prepared = new PreparedMailChange(changes, (call.MailIds ?? []).Where(mailId => !foundMailIds.Contains(mailId)).ToList(), unconfirmedCount);
        return prepared.MailCount > 0 ? prepared : throw NothingToChange(call, prepared, confirmed is not null);
    }

    /// <summary>
    /// Finds the mails of one mailbox which the call is about.
    /// </summary>
    private async Task<PickedMails> PickAsync(DataSourceMailbox mailbox, MailChangeCall call, CancellationToken token)
    {
        var coverage = await changeService.GetCoverageAsync(mailbox, token) ?? throw IndexNotReadable();
        if (call.MailIds is not null)
        {
            var mails = await changeService.GetSummariesAsync(mailbox, call.MailIds, token) ?? throw IndexNotReadable();
            return new(mailbox, coverage, mails.Select(mail => mail.MailId).ToList(), null, false);
        }

        var filter = call.Conditions.ForMailbox(coverage.Folders);
        if (call.Conditions.NamesFolder && filter.FolderPaths is { Count: 0 })
            return new(mailbox, coverage, [], filter.FolderPaths, true);

        return new(mailbox, coverage, await changeService.FindMailIdsAsync(mailbox, filter, token) ?? throw IndexNotReadable(), filter.FolderPaths, false);
    }

    /// <summary>
    /// What becomes of the mails of one mailbox.
    /// </summary>
    /// <exception cref="ArgumentException">The mails are to move, but the mailbox has no such folder.</exception>
    private static MailChangeAction GetAction(MailChangeCall call, PickedMails pick)
    {
        if (call.IsDeletion)
            return MailChangeAction.Delete();

        if (call.TargetFolder is null)
            return MailChangeAction.Mark(call.SetRead, call.SetFlagged);

        return MailChangeAction.MoveTo(pick.MailIds.Count is 0 ? call.TargetFolder : FindTargetFolder(pick, call.TargetFolder));
    }

    /// <summary>
    /// Finds the folder to move mails into by the path the model wrote, regardless of case unless that leaves several.
    /// </summary>
    /// <exception cref="ArgumentException">The mailbox has no such folder, or no mails can be sorted into it.</exception>
    private static string FindTargetFolder(PickedMails pick, string targetFolder)
    {
        var folders = ChangeableMailFolders.FromIndex(pick.Coverage.Folders, pick.Mailbox.RootFolder);
        var paths = pick.Coverage.Folders.Select(folder => folder.Path).Where(folders.TakesMails).ToList();
        if (paths.Contains(targetFolder, StringComparer.Ordinal))
            return targetFolder;

        var similarPaths = paths.Where(path => path.Equals(targetFolder, StringComparison.OrdinalIgnoreCase)).ToList();
        return similarPaths.Count is 1
            ? similarPaths[0]
            : throw new ArgumentException($"Argument '{MoveMailsTool.TARGET_FOLDER_ARGUMENT}' names no folder of the mailbox which AI Studio can move mails into. {WhereToFindFolders()}");
    }

    private static string WhereToFindFolders() => $"{ToolSelectionRules.LIST_MAIL_FOLDERS_TOOL_ID} finds the folders of a mailbox by their names, and shows the full path to pass.";

    private async Task<IReadOnlyList<string>> ReadSubjectsAsync(PreparedMailChange prepared, int maxSubjects, CancellationToken token)
    {
        var subjects = new List<string>();
        foreach (var change in prepared.Mailboxes)
        {
            var mails = await changeService.GetSummariesAsync(change.Mailbox, change.Request.MailIds.Take(maxSubjects - subjects.Count).ToList(), token) ?? throw IndexNotReadable();
            subjects.AddRange(mails.Select(mail => mail.Subject));
        }

        return subjects;
    }

    /// <summary>
    /// Changes the mails, one mailbox after the other.
    /// </summary>
    /// <returns>What came of it, by the id of the mailbox. A mailbox is missing when nothing was to change there, or when the user stopped the call before.</returns>
    private async Task<IReadOnlyDictionary<string, MailboxChangeOutcome>> ChangeAsync(PreparedMailChange prepared, Action<ToolProgress> reportProgress, CancellationToken stopToken)
    {
        var outcomes = new Dictionary<string, MailboxChangeOutcome>(StringComparer.Ordinal);
        var doneCount = 0;
        foreach (var request in prepared.Mailboxes.Select(change => change.Request).Where(request => request.MailIds.Count > 0))
        {
            if (stopToken.IsCancellationRequested)
                break;

            var earlierCount = doneCount;
            outcomes[request.MailboxId] = await changeService.ChangeAsync(request, progress => Report(progress with { DoneCount = earlierCount + progress.DoneCount, TotalCount = prepared.MailCount }), stopToken);
            doneCount += request.MailIds.Count;
        }

        return outcomes;

        void Report(MailboxChangeProgress progress) => reportProgress(new(MailboxChangeTexts.DescribeProgress(progress), (double)progress.DoneCount / progress.TotalCount));
    }

    private static ToolExecutionBlockedException IndexNotReadable() => new(TB("The index of the mailboxes cannot be read right now, so nobody can tell which mails to change."));

    /// <summary>
    /// Says why a call changes nothing.
    /// </summary>
    private static Exception NothingToChange(MailChangeCall call, PreparedMailChange prepared, bool wasConfirmed)
    {
        if (wasConfirmed)
            return new ToolExecutionBlockedException(TB("None of the confirmed mails is still there to be changed this way, so nothing changed."));

        var hasMailsDone = prepared.Mailboxes.Any(change => change.Preview.Count(MailChangeResult.ALREADY_DONE) > 0);
        var hasMailsOutside = prepared.Mailboxes.Any(change => change.Preview.Count(MailChangeResult.OUTSIDE_ROOT) > 0);
        return (hasMailsDone, hasMailsOutside) switch
        {
            (true, true) => new ToolExecutionBlockedException(TB("None of these mails can be changed: they are already as requested, or they lie outside the folder in which AI Studio may change mails.")),
            (false, true) => new ToolExecutionBlockedException(TB("These mails lie outside the folder in which AI Studio may change mails, so nothing changed.")),
            (true, false) when call.TargetFolder is null => new ToolExecutionBlockedException(TB("These mails are already marked this way, so nothing changed.")),
            (true, false) => new ToolExecutionBlockedException(TB("These mails already lie in this folder, so nothing changed.")),
            _ when call.MailIds is null => new ToolExecutionBlockedException(TB("No mail in the index of AI Studio meets these conditions, so nothing changed.")),
            _ => new ArgumentException($"Argument '{MailChangeArguments.MAIL_IDS_ARGUMENT}' names no mail in the mailboxes you may change. A mail_id comes from a result of {ToolSelectionRules.SEARCH_MAILS_TOOL_ID}. A mail which was deleted, or moved out of the folders AI Studio indexes, has none any more."),
        };
    }

    /// <summary>
    /// The mails of one mailbox which a call is about, whether they have to change or not.
    /// </summary>
    /// <param name="Mailbox">The mailbox.</param>
    /// <param name="Coverage">Its folders, and how far its index reaches.</param>
    /// <param name="MailIds">The mails.</param>
    /// <param name="SourceFolderPaths">The folders the conditions named, or null when it does not matter where the mails lie.</param>
    /// <param name="FolderIsMissing">Whether the mailbox has none of the folders the conditions named.</param>
    private sealed record PickedMails(DataSourceMailbox Mailbox, MailboxCoverage Coverage, IReadOnlyList<string> MailIds, IReadOnlyCollection<string>? SourceFolderPaths, bool FolderIsMissing);
}