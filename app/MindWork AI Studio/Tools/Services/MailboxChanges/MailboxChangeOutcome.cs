namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// What came of a change in a mailbox.
/// </summary>
/// <param name="Status">How it ended.</param>
/// <param name="ChangeId">The change to undo, or null when nothing was sent to the server.</param>
/// <param name="Results">What became of each mail, by its id.</param>
/// <param name="LeftIndexCount">How many of the changed mails are no longer in the index, since only their flag, or the folder for drafts, kept them there despite their age.</param>
/// <param name="ElsewhereCount">How many of the moved or deleted mails still lie in another folder of the user as well.</param>
/// <param name="IsSyncRequested">Whether a sync is on its way, since the server turned out not to stand as the index says.</param>
public sealed record MailboxChangeOutcome(MailboxChangeStatus Status, Guid? ChangeId, IReadOnlyDictionary<string, MailChangeResult> Results, int LeftIndexCount = 0, int ElsewhereCount = 0, bool IsSyncRequested = false)
{
    /// <summary>
    /// Counts the mails with the given result.
    /// </summary>
    /// <param name="result">The result.</param>
    public int Count(MailChangeResult result) => this.Results.Values.Count(mailResult => mailResult == result);
}