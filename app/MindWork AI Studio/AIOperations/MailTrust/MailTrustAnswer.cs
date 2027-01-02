namespace AIStudio.AIOperations.MailTrust;

/// <summary>
/// What a model writes about the warning signs of a mail.
/// </summary>
public sealed record MailTrustAnswer
{
    /// <summary>
    /// The names of the MailContentSign members which the model found.
    /// </summary>
    public List<string?>? Signs { get; set; }

    public List<string?>? Reasons { get; set; }

    /// <summary>
    /// The name of a MailTrustLevel.
    /// </summary>
    public string? Level { get; set; }
}