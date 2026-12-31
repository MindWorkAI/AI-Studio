using AIStudio.Tools.Databases.ProvenanceStore;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// Which mails of a mailbox are supposed to change, and how.
/// </summary>
/// <param name="OwnerId">The chat the change is made in, which can undo it later.</param>
/// <param name="MailboxId">The mailbox.</param>
/// <param name="Action">What becomes of the mails.</param>
/// <param name="MailIds">The mails. Exactly these may change, whatever arrives meanwhile.</param>
/// <param name="SourceFolderPaths">The folders the user picked the mails from, or null when it does not matter where they lie. A move takes a mail only out of these.</param>
public sealed record MailboxChangeRequest(Guid OwnerId, string MailboxId, MailChangeAction Action, IReadOnlyList<string> MailIds, IReadOnlyCollection<string>? SourceFolderPaths = null);