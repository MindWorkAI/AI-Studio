using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// Carries out what a MailboxChangeRequest asks for.
/// </summary>
/// <param name="journal">Where to note the change.</param>
/// <param name="change">The change.</param>
/// <param name="request">What was asked for.</param>
/// <param name="reportProgress">Learns how far the change has got, or null when nobody wants to know.</param>
/// <param name="logger">The log.</param>
internal sealed class RequestedMailboxChange(ProvenanceStoreClient journal, MailboxChange change, MailboxChangeRequest request, Action<MailboxChangeProgress>? reportProgress, ILogger logger) : MailboxChangeRun(journal, change, new(request.MailIds, reportProgress), logger)
{
    /// <summary>
    /// In how many folders each mail of the current plan still has to change.
    /// </summary>
    private readonly Dictionary<string, int> openPlaces = new(StringComparer.Ordinal);

    private int nextMailIndex;

    protected override async Task<IReadOnlyList<MailChangeStep>> PlanNextAsync(MailChangeWorkplace workplace)
    {
        if (request.Action.IsDeletion)
            this.Refusal = await this.PrepareDeletionFolderAsync(workplace, false);
        else if (request.Action.TargetFolderPath is { } targetFolderPath && !workplace.Folders.TakesMails(targetFolderPath))
            this.Refusal = MailboxChangeStatus.TARGET_NOT_AVAILABLE;

        if (this.Refusal is not null)
            return [];

        var mailIds = this.Tally.MailIds;
        while (true)
        {
            while (this.nextMailIndex < mailIds.Count && this.Tally.IsFinished(mailIds[this.nextMailIndex]))
                this.nextMailIndex++;

            var nextMailIds = mailIds.Skip(this.nextMailIndex).Where(mailId => !this.Tally.IsFinished(mailId)).Take(MAX_MAILS_PER_PLAN).ToList();
            if (nextMailIds.Count is 0)
                return [];

            var places = await workplace.Index.GetMailPlacesAsync(workplace.MailboxId, nextMailIds, CancellationToken.None);
            var plan = MailChangePlan.Create(nextMailIds, places, this.Change.Action, workplace.Folders, request.SourceFolderPaths, workplace.ReceivedSince);
            foreach (var (mailId, result) in plan.Settled)
            {
                this.Tally.Merge(mailId, result);
                this.Tally.Finish(mailId);
            }

            this.openPlaces.Clear();
            foreach (var item in plan.Steps.SelectMany(step => step.Items))
                this.openPlaces[item.MailId] = this.openPlaces.GetValueOrDefault(item.MailId) + 1;

            if (plan.Steps.Count is 0)
                continue;

            if (this.Change.Action is not { IsDeletion: true, TargetFolderPath: null })
                return plan.Steps;

            this.Refusal = await this.PrepareDeletionFolderAsync(workplace, true);
            return this.Refusal is null ? plan.Steps.Select(step => step with { Action = this.Change.Action }).ToList() : [];
        }
    }

    /// <summary>
    /// Finds out into which folder the deleted mails go, and whether it can take them.
    /// </summary>
    /// <remarks>
    /// Once it is known, the change keeps to it, even when somebody changes the settings meanwhile: all of its
    /// mails go into the same folder, which the journal names to undo it.<br/><br/>
    /// A folder the user chose is never created. It may have got another name, and the user should decide what
    /// happens then.
    /// </remarks>
    /// <param name="workplace">The connection and all that belongs to it.</param>
    /// <param name="createsFolder">Whether mails are about to go there, so that the folder AI Studio uses by default has to exist now.</param>
    /// <returns>Why no mail can be deleted, or null when nothing speaks against it.</returns>
    private async Task<MailboxChangeStatus?> PrepareDeletionFolderAsync(MailChangeWorkplace workplace, bool createsFolder)
    {
        if (this.Change.Action.TargetFolderPath is not null)
            return workplace.DeletionFolder is null ? MailboxChangeStatus.DELETION_FOLDER_MISSING : null;

        // Or a folder would come about which stays empty:
        if (!workplace.Connector.MovesMailsSafely)
            return MailboxChangeStatus.MOVING_NOT_SUPPORTED;

        var chosenFolder = workplace.Lease.Mailbox.DeletionFolder;
        var isChosen = !string.IsNullOrEmpty(chosenFolder);
        if (!isChosen && MailDeletionFolder.NeedsChoice(workplace.ServerFolders))
            return MailboxChangeStatus.DELETION_FOLDER_NOT_CHOSEN;

        if (createsFolder && !isChosen)
        {
            try
            {
                await workplace.CreateDeletionFolderAsync();
            }
            catch (MailboxConnectionException exception) when (exception.Failure is MailboxConnectionFailure.SERVER_ERROR)
            {
                return MailboxChangeStatus.SERVER_REFUSED;
            }
        }

        if (MailDeletionFolder.Find(workplace.ServerFolders, chosenFolder) is not { } folder)
            return isChosen || createsFolder ? MailboxChangeStatus.DELETION_FOLDER_MISSING : null;

        if (!MailDeletionFolder.IsSuitable(folder, workplace.ServerFolders, workplace.Lease.Account))
            return MailboxChangeStatus.DELETION_FOLDER_UNSUITABLE;

        if (!await workplace.UseDeletionFolderAsync(folder.FullName))
            return MailboxChangeStatus.DELETION_FOLDER_MISSING;

        this.Change = this.Change with { Action = MailChangeAction.DeleteInto(folder.FullName) };
        return null;
    }

    /// <inheritdoc />
    /// <remarks>
    /// A batch which is settled over a new connection still belongs to the plan which was made over the old one.
    /// </remarks>
    protected override void Record(MailChangeStep step, MailChangeItem item, MailChangeResult result)
    {
        this.Tally.Merge(item.MailId, result);
        if (!this.openPlaces.TryGetValue(item.MailId, out var openPlaceCount))
            return;

        this.openPlaces[item.MailId] = openPlaceCount - 1;
        if (openPlaceCount is 1)
            this.Tally.Finish(item.MailId);
    }
}