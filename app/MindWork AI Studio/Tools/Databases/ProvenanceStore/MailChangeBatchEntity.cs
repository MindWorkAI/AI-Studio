namespace AIStudio.Tools.Databases.ProvenanceStore;

/// <summary>
/// The row of a MailChangeBatch.
/// </summary>
internal sealed class MailChangeBatchEntity
{
    public string Id { get; set; } = string.Empty;

    public string ChangeId { get; set; } = string.Empty;

    /// <summary>
    /// The place of the batch within its change, starting at zero.
    /// </summary>
    public int Position { get; set; }

    public string FolderPath { get; set; } = string.Empty;

    public long UidValidity { get; set; }

    public bool? SetSeen { get; set; }

    public bool? SetFlagged { get; set; }

    public string? TargetFolderPath { get; set; }

    public long? TargetUidValidity { get; set; }

    public long? TargetUidNext { get; set; }

    public string? UndoesBatchId { get; set; }

    public List<MailChangeEntryEntity> Mails { get; set; } = [];
}