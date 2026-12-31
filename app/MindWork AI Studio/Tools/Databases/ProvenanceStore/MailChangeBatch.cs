namespace AIStudio.Tools.Databases.ProvenanceStore;

/// <summary>
/// Mails of one folder which a change sends to the server in one step.
/// </summary>
/// <remarks>
/// It is stored before the step begins. Should AI Studio crash or the connection break, it tells
/// where to look for these mails, and how to change them back.
/// </remarks>
/// <param name="Id">The id of the batch.</param>
/// <param name="FolderPath">The full path of the folder the mails lay in.</param>
/// <param name="UidValidity">The UIDVALIDITY of that folder, to which the UIDs of the mails belong.</param>
/// <param name="Action">What becomes of the mails in this step.</param>
/// <param name="TargetUidValidity">The UIDVALIDITY of the folder they move into, or null when they stay.</param>
/// <param name="TargetUidNext">The UID the server was going to give the next mail in that folder before the step, or null when they stay. Every moved mail got this one or a higher one.</param>
/// <param name="UndoesBatchId">The batch whose mails this one changes back, or null.</param>
/// <param name="Mails">The mails, each with another UID.</param>
public sealed record MailChangeBatch(Guid Id, string FolderPath, long UidValidity, MailChangeAction Action, long? TargetUidValidity, long? TargetUidNext, Guid? UndoesBatchId, IReadOnlyList<MailChangeEntry> Mails);