namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// What is known about the warning signs of a mail.
/// </summary>
/// <param name="Facts">What AI Studio found out by itself, as of now. Its texts come from the mail and passed no filter for prompt injections.</param>
/// <param name="Rating">What a model thought about the mail before, or null when none rated it.</param>
public sealed record MailTrustAssessment(MailTrustFacts Facts, MailTrustRating? Rating)
{
    /// <summary>
    /// The level of the mail, which is never better than the facts allow, or null when no model rated it.
    /// </summary>
    public MailTrustLevel? Level => this.Rating is { } rating ? MailTrustLimits.Apply(rating.Level, this.Facts) : null;
}