using AIStudio.Tools.Databases.ProvenanceStore;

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
        if (request.Action.TargetFolderPath is { } targetFolderPath && !workplace.Folders.TakesMails(targetFolderPath))
        {
            this.Refusal = MailboxChangeStatus.TARGET_NOT_AVAILABLE;
            return [];
        }

        var mailIds = this.Tally.MailIds;
        while (true)
        {
            while (this.nextMailIndex < mailIds.Count && this.Tally.IsFinished(mailIds[this.nextMailIndex]))
                this.nextMailIndex++;

            var nextMailIds = mailIds.Skip(this.nextMailIndex).Where(mailId => !this.Tally.IsFinished(mailId)).Take(MAX_MAILS_PER_PLAN).ToList();
            if (nextMailIds.Count is 0)
                return [];

            var places = await workplace.Index.GetMailPlacesAsync(workplace.MailboxId, nextMailIds, CancellationToken.None);
            var plan = MailChangePlan.Create(nextMailIds, places, request.Action, workplace.Folders, request.SourceFolderPaths, workplace.ReceivedSince);
            foreach (var (mailId, result) in plan.Settled)
            {
                this.Tally.Merge(mailId, result);
                this.Tally.Finish(mailId);
            }

            this.openPlaces.Clear();
            foreach (var item in plan.Steps.SelectMany(step => step.Items))
                this.openPlaces[item.MailId] = this.openPlaces.GetValueOrDefault(item.MailId) + 1;

            if (plan.Steps.Count > 0)
                return plan.Steps;
        }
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