namespace AIStudio.Tools.Databases.ProvenanceStore;

/// <summary>
/// The row of a MailChangeEntry. It names the mail by its id and UIDs only, never by its subject or an address.
/// </summary>
internal sealed class MailChangeEntryEntity
{
    public string BatchId { get; set; } = string.Empty;

    public long Uid { get; set; }

    public string MailId { get; set; } = string.Empty;

    public bool WasSeen { get; set; }

    public bool WasFlagged { get; set; }

    /// <summary>
    /// The name of a MailChangeState.
    /// </summary>
    public string State { get; set; } = string.Empty;

    public long? NewUid { get; set; }

    public long? UndoesUid { get; set; }
}