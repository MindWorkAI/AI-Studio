using AIStudio.Tools.Databases.ProvenanceStore;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// Carries out what a MailboxChangeRequest asks for.
/// </summary>
/// <param name="journal">Where to note the change.</param>
/// <param name="change">The change.</param>
/// <param name="request">What was asked for.</param>
/// <param name="reportProgress">Tells how far the change has got, or null when nobody wants to know.</param>
/// <param name="logger">The log.</param>
internal sealed class RequestedMailboxChange(ProvenanceStoreClient journal, MailboxChange change, MailboxChangeRequest request, Action<MailboxChangeProgress>? reportProgress, ILogger logger) : MailboxChangeRun(journal, change, logger)
{
    /// <summary>
    /// For how many mails at once the index tells where they lie.
    /// </summary>
    /// <remarks>
    /// About as many as change before the connection goes back. Whatever happens to the other mails until then is thus known when it is their turn.
    /// </remarks>
    private const int MAX_MAILS_PER_PLAN = 20 * MAX_MAILS_PER_BATCH;

    private readonly List<string> mailIds = request.MailIds.Distinct(StringComparer.Ordinal).ToList();
    private readonly Dictionary<string, MailChangeResult> results = new(StringComparer.Ordinal);
    private readonly HashSet<string> finishedMailIds = new(StringComparer.Ordinal);

    /// <summary>
    /// In how many folders each mail of the current plan still has to change.
    /// </summary>
    private readonly Dictionary<string, int> openPlaces = new(StringComparer.Ordinal);

    private int nextMailIndex;

    /// <summary>
    /// Tells what became of the mails so far.
    /// </summary>
    public IReadOnlyDictionary<string, MailChangeResult> GetResults()
    {
        var uncertainMailIds = this.UncertainItems.Select(item => item.MailId).ToHashSet(StringComparer.Ordinal);
        return this.mailIds.ToDictionary(
            mailId => mailId,
            mailId => uncertainMailIds.Contains(mailId) ? MailChangeResult.UNCERTAIN : this.results.GetValueOrDefault(mailId, MailChangeResult.NOT_REACHED),
            StringComparer.Ordinal);
    }

    /// <summary>
    /// Tells that the change waits for its turn.
    /// </summary>
    public void ReportWaiting() => reportProgress?.Invoke(new(this.finishedMailIds.Count, this.mailIds.Count, true));

    protected override void ReportProgress() => reportProgress?.Invoke(new(this.finishedMailIds.Count, this.mailIds.Count, false));

    protected override async Task<IReadOnlyList<MailChangeStep>> PlanNextAsync(MailChangeWorkplace workplace)
    {
        if (request.Action.TargetFolderPath is { } targetFolderPath && !workplace.Folders.TakesMails(targetFolderPath))
        {
            this.Refusal = MailboxChangeStatus.TARGET_NOT_AVAILABLE;
            return [];
        }

        while (true)
        {
            while (this.nextMailIndex < this.mailIds.Count && this.finishedMailIds.Contains(this.mailIds[this.nextMailIndex]))
                this.nextMailIndex++;

            var nextMailIds = this.mailIds.Skip(this.nextMailIndex).Where(mailId => !this.finishedMailIds.Contains(mailId)).Take(MAX_MAILS_PER_PLAN).ToList();
            if (nextMailIds.Count is 0)
                return [];

            var places = await workplace.Index.GetMailPlacesAsync(workplace.MailboxId, nextMailIds, CancellationToken.None);
            var plan = MailChangePlan.Create(nextMailIds, places, request.Action, workplace.Folders, request.SourceFolderPaths, workplace.ReceivedSince);
            foreach (var (mailId, result) in plan.Settled)
                this.Finish(mailId, result);

            this.openPlaces.Clear();
            foreach (var item in plan.Steps.SelectMany(step => step.Items))
                this.openPlaces[item.MailId] = this.openPlaces.GetValueOrDefault(item.MailId) + 1;

            if (plan.Steps.Count > 0)
                return plan.Steps;
        }
    }

    protected override void Record(MailChangeStep step, MailChangeItem item, MailChangeResult result)
    {
        this.Merge(item.MailId, result);

        // Settled over a new connection, the mail belongs to no plan yet. The next one finds what is left of it:
        if (!this.openPlaces.TryGetValue(item.MailId, out var openPlaceCount))
            return;

        this.openPlaces[item.MailId] = openPlaceCount - 1;
        if (openPlaceCount is 1)
            this.finishedMailIds.Add(item.MailId);
    }

    private void Finish(string mailId, MailChangeResult result)
    {
        this.Merge(mailId, result);
        this.finishedMailIds.Add(mailId);
    }

    private void Merge(string mailId, MailChangeResult result)
    {
        if (result > this.results.GetValueOrDefault(mailId, MailChangeResult.NOT_REACHED))
            this.results[mailId] = result;
    }
}