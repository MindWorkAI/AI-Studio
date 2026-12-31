namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// What a change would do to a mailbox as the index knows it.
/// </summary>
/// <param name="ChangeableCount">How many mails would change.</param>
/// <param name="AlreadyDoneCount">How many mails are already as they are supposed to be.</param>
/// <param name="OutsideRootCount">How many mails would stay as they are, since they lie outside the root folder of the mailbox.</param>
/// <param name="LeavingIndexCount">How many mails would no longer be in the index afterward, cf. MailboxChangeOutcome.LeftIndexCount.</param>
/// <param name="IsTargetAvailable">False when the mails cannot be moved into the given folder.</param>
public sealed record MailboxChangePreview(int ChangeableCount, int AlreadyDoneCount, int OutsideRootCount, int LeavingIndexCount, bool IsTargetAvailable);