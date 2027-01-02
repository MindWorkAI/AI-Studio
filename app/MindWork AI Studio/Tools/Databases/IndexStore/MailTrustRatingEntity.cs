namespace AIStudio.Tools.Databases.IndexStore;

/// <summary>
/// What a model thought about the warning signs of one mail, one row per checked mail.
/// </summary>
/// <remarks>
/// Only what the model said is kept. What AI Studio notices by itself changes as soon as the user writes to somebody, so it is
/// worked out anew every time. Indexing a mail again keeps its row in mail_messages, and so this one as well; the row goes once
/// the mail leaves the mailbox, or its index is rebuilt.
/// </remarks>
internal sealed class MailTrustRatingEntity
{
    public string ParentFileId { get; set; } = string.Empty;

    /// <summary>
    /// The hash of the mail which the model saw, cf. MailMessageEntity. A rating of another content does not count.
    /// </summary>
    public string MailHash { get; set; } = string.Empty;

    /// <summary>
    /// The version of the question the model answered. An answer to an earlier question does not count.
    /// </summary>
    public int RatingVersion { get; set; }

    /// <summary>
    /// The level the model chose, stored by name.
    /// </summary>
    public string Level { get; set; } = string.Empty;

    /// <summary>
    /// Why the model chose the level, one reason per line, as plain text which passed the filter for prompt injections.
    /// </summary>
    public string Reasons { get; set; } = string.Empty;

    /// <summary>
    /// The name of the provider which rated the mail, as the user knew it then.
    /// </summary>
    public string ProviderName { get; set; } = string.Empty;

    /// <summary>
    /// The model which rated the mail.
    /// </summary>
    public string ModelName { get; set; } = string.Empty;

    public DateTimeOffset RatedAtUtc { get; set; }
}