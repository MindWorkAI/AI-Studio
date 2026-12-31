using AIStudio.Tools.Databases.ProvenanceStore;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// A mail which does not change back, and why.
/// </summary>
/// <param name="BatchId">The batch which changed the mail.</param>
/// <param name="Mail">The mail within that batch.</param>
/// <param name="Result">Why it stays as it is.</param>
internal sealed record SettledMailUndo(Guid BatchId, MailChangeEntry Mail, MailChangeResult Result);