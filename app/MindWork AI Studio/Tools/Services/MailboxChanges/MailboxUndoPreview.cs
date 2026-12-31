namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// What undoing a change would do, as far as the index knows.
/// </summary>
/// <param name="MailCount">How many mails are to change back.</param>
/// <param name="MovedOnCount">How many of them would stay where they are, since they no longer lie in the folder AI Studio had moved them into.</param>
/// <param name="ForgottenCount">How many of them the index no longer holds. Those which are still in the mailbox have to be embedded again afterward.</param>
public sealed record MailboxUndoPreview(int MailCount, int MovedOnCount, int ForgottenCount);