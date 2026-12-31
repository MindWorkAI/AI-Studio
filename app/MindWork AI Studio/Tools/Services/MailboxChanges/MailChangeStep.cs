using AIStudio.Tools.Databases.ProvenanceStore;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// The mails of one folder which change in the same way.
/// </summary>
/// <param name="FolderPath">The full path of the folder.</param>
/// <param name="UidValidity">The UIDVALIDITY the UIDs of the mails belong to.</param>
/// <param name="Action">What becomes of the mails.</param>
/// <param name="Items">The mails.</param>
/// <param name="UndoesBatchId">The batch whose mails change back, or null.</param>
internal sealed record MailChangeStep(string FolderPath, long UidValidity, MailChangeAction Action, IReadOnlyList<MailChangeItem> Items, Guid? UndoesBatchId = null);