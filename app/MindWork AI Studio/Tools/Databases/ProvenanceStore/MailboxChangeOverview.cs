namespace AIStudio.Tools.Databases.ProvenanceStore;

/// <summary>
/// A change in a mailbox, and what became of its mails.
/// </summary>
/// <param name="Change">The change.</param>
/// <param name="MailCounts">How many mails there are in each state. A mail which changed in several folders counts once. A state without any mail is missing.</param>
public sealed record MailboxChangeOverview(MailboxChange Change, IReadOnlyDictionary<MailChangeState, int> MailCounts)
{
    /// <summary>
    /// Counts the mails in a state.
    /// </summary>
    /// <param name="state">The state.</param>
    public int Count(MailChangeState state) => this.MailCounts.GetValueOrDefault(state);

    /// <summary>
    /// How many mails could still be changed back.
    /// </summary>
    /// <remarks>
    /// Those whose outcome nobody knows yet count as well: undoing finds out what became of them.
    /// </remarks>
    public int UndoableCount => this.Count(MailChangeState.CHANGED) + this.Count(MailChangeState.PENDING);
}