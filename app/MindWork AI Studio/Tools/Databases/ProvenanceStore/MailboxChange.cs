namespace AIStudio.Tools.Databases.ProvenanceStore;

/// <summary>
/// A change of mails in one mailbox, which the user can undo.
/// </summary>
/// <param name="Id">The id of the change.</param>
/// <param name="OwnerId">To whom the change belongs, which is the chat it was made in. When the owner is deleted, so is the change, and nobody can undo it any more.</param>
/// <param name="MailboxId">The mailbox.</param>
/// <param name="Action">What becomes of the mails. For a change which undoes another one, what the other one did.</param>
/// <param name="CreatedAtUtc">When it began.</param>
/// <param name="UndoesChangeId">The change which this one undoes, or null.</param>
public sealed record MailboxChange(Guid Id, Guid OwnerId, string MailboxId, MailChangeAction Action, DateTimeOffset CreatedAtUtc, Guid? UndoesChangeId = null);