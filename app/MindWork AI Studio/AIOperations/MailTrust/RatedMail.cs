namespace AIStudio.AIOperations.MailTrust;

/// <summary>
/// What a model learns about the mail it rates.
/// </summary>
/// <remarks>
/// Every text comes from the mail, so whoever wrote it chose all of them. MailTrustService filters them for prompt injections
/// before they get here.
/// </remarks>
public sealed record RatedMail
{
    public string Subject { get; init; } = string.Empty;

    /// <summary>
    /// The senders, each with the name and the address.
    /// </summary>
    public IReadOnlyList<string> From { get; init; } = [];

    /// <summary>
    /// The addresses for answers, when the mail names any.
    /// </summary>
    public IReadOnlyList<string> ReplyTo { get; init; } = [];

    /// <summary>
    /// The first recipients, those in copy included.
    /// </summary>
    public IReadOnlyList<string> Recipients { get; init; } = [];

    /// <summary>
    /// When the mail arrived, as the user would read it.
    /// </summary>
    public string Received { get; init; } = string.Empty;

    /// <summary>
    /// The servers to which the links of the mail lead.
    /// </summary>
    public IReadOnlyList<string> LinkServers { get; init; } = [];

    /// <summary>
    /// The names of the attachments.
    /// </summary>
    public IReadOnlyList<string> Attachments { get; init; } = [];

    /// <summary>
    /// The text, or its beginning; empty when the mail has none or its content is encrypted.
    /// </summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>
    /// Whether Text is only the beginning.
    /// </summary>
    public bool IsTextCut { get; init; }
}