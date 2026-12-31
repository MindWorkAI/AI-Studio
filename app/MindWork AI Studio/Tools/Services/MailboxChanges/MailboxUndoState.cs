namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// How it stands with undoing a change.
/// </summary>
/// <param name="Progress">How far it has got.</param>
/// <param name="Outcome">What came of it, or null while it still runs.</param>
public sealed record MailboxUndoState(MailboxChangeProgress Progress, MailboxChangeOutcome? Outcome)
{
    public bool IsRunning => this.Outcome is null;
}