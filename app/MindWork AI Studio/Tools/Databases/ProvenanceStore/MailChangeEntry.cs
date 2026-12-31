namespace AIStudio.Tools.Databases.ProvenanceStore;

/// <summary>
/// One mail within a MailChangeBatch.
/// </summary>
/// <param name="MailId">The id of the mail in the index.</param>
/// <param name="Uid">The UID it had in its folder.</param>
/// <param name="WasSeen">Whether it counted as read before.</param>
/// <param name="WasFlagged">Whether it was flagged before.</param>
/// <param name="State">What became of it.</param>
/// <param name="NewUid">Its UID in the folder it moved into, or null when it did not move, or the server did not tell.</param>
/// <param name="UndoesUid">The UID by which the undone batch knows the mail, cf. MailChangeBatch.UndoesBatchId, or null.</param>
public sealed record MailChangeEntry(string MailId, long Uid, bool WasSeen, bool WasFlagged, MailChangeState State = MailChangeState.PENDING, long? NewUid = null, long? UndoesUid = null);