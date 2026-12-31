namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// What a change would do to a mailbox as the index knows it.
/// </summary>
/// <param name="ChangeableMailIds">The mails which would change, in the order they were asked for.</param>
/// <param name="Unchanged">Why each of the other mails would stay as it is.</param>
/// <param name="LeavingIndexCount">How many mails would no longer be in the index afterward, cf. MailboxChangeOutcome.LeftIndexCount.</param>
/// <param name="IsTargetAvailable">False when the mails cannot be moved into the given folder.</param>
public sealed record MailboxChangePreview(IReadOnlyList<string> ChangeableMailIds, IReadOnlyDictionary<string, MailChangeResult> Unchanged, int LeavingIndexCount, bool IsTargetAvailable)
{
    /// <summary>
    /// Counts the mails which would stay as they are for the given reason.
    /// </summary>
    /// <param name="result">The reason.</param>
    public int Count(MailChangeResult result) => this.Unchanged.Values.Count(reason => reason == result);
}