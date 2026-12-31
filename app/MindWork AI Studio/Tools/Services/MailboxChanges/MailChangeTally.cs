namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// Keeps count of what became of the mails which are supposed to change.
/// </summary>
/// <param name="mailIds">The mails.</param>
/// <param name="reportProgress">Learns how far the change has got, or null when nobody wants to know.</param>
internal sealed class MailChangeTally(IEnumerable<string> mailIds, Action<MailboxChangeProgress>? reportProgress)
{
    private readonly Dictionary<string, MailChangeResult> results = new(StringComparer.Ordinal);
    private readonly HashSet<string> finishedMailIds = new(StringComparer.Ordinal);

    /// <summary>
    /// The mails, each once.
    /// </summary>
    public IReadOnlyList<string> MailIds { get; } = mailIds.Distinct(StringComparer.Ordinal).ToList();

    /// <summary>
    /// Whether it is settled what became of a mail in all of its folders.
    /// </summary>
    /// <param name="mailId">The id of the mail.</param>
    public bool IsFinished(string mailId) => this.finishedMailIds.Contains(mailId);

    /// <summary>
    /// Takes note of what became of a mail in one of its folders.
    /// </summary>
    /// <param name="mailId">The id of the mail.</param>
    /// <param name="result">What became of it. It counts only when nothing which comes later in MailChangeResult is known already.</param>
    public void Merge(string mailId, MailChangeResult result)
    {
        if (result > this.results.GetValueOrDefault(mailId, MailChangeResult.NOT_REACHED))
            this.results[mailId] = result;
    }

    /// <summary>
    /// Takes note that nothing more happens to a mail.
    /// </summary>
    /// <param name="mailId">The id of the mail.</param>
    public void Finish(string mailId) => this.finishedMailIds.Add(mailId);

    /// <summary>
    /// Tells how far the change has got.
    /// </summary>
    /// <param name="isWaiting">Whether the change waits for its turn.</param>
    public void Report(bool isWaiting) => reportProgress?.Invoke(new(this.finishedMailIds.Count, this.MailIds.Count, isWaiting));

    /// <summary>
    /// Tells what became of the mails so far.
    /// </summary>
    /// <param name="uncertainMailIds">Those of which nobody knows right now, whatever became of them elsewhere.</param>
    public IReadOnlyDictionary<string, MailChangeResult> GetResults(IEnumerable<string> uncertainMailIds)
    {
        var uncertainIds = uncertainMailIds.ToHashSet(StringComparer.Ordinal);
        return this.MailIds.ToDictionary(
            mailId => mailId,
            mailId => uncertainIds.Contains(mailId) ? MailChangeResult.UNCERTAIN : this.results.GetValueOrDefault(mailId, MailChangeResult.NOT_REACHED),
            StringComparer.Ordinal);
    }
}