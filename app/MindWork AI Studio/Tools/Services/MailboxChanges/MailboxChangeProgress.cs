namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// How far a change in a mailbox has got.
/// </summary>
/// <param name="DoneCount">For how many mails it is settled what became of them.</param>
/// <param name="TotalCount">How many mails there are.</param>
/// <param name="IsWaiting">Whether the change waits for its turn, e.g., until a sync gives the connection back.</param>
public readonly record struct MailboxChangeProgress(int DoneCount, int TotalCount, bool IsWaiting);