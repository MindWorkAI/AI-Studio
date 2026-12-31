namespace AIStudio.Tools.Databases.ProvenanceStore;

/// <summary>
/// What the server shows about a mail after a step.
/// </summary>
/// <param name="State">What became of the mail.</param>
/// <param name="NewUid">Its UID in the folder it moved into, or null when it did not move, or the server did not tell.</param>
public sealed record MailChangeOutcome(MailChangeState State, long? NewUid = null);