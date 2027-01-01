namespace AIStudio.Tools.Databases.ProvenanceStore;

/// <summary>
/// The row of a MailboxChange.
/// </summary>
internal sealed class MailboxChangeEntity
{
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// The chat the change was made in. Called owner, since other parts of AI Studio may change mails one day.
    /// </summary>
    public string OwnerId { get; set; } = string.Empty;

    public string MailboxId { get; set; } = string.Empty;

    public bool? SetSeen { get; set; }

    public bool? SetFlagged { get; set; }

    public string? TargetFolderPath { get; set; }

    /// <summary>
    /// Whether the mails moved because the user wanted them deleted. Its steps do not say so, they only move mails.
    /// </summary>
    public bool IsDeletion { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public string? UndoesChangeId { get; set; }

    public List<MailChangeBatchEntity> Batches { get; set; } = [];
}