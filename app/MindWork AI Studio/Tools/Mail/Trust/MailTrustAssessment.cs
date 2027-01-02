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

    /// <summary>
    /// The level the user sees. Without a model, nothing speaks for a mail, but what AI Studio found out may suffice to speak against it.
    /// </summary>
    public MailTrustLevel? ShownLevel => this.Level ?? (MailTrustLimits.BestLevelFor(this.Facts) is >= MailTrustLevel.SUSPICIOUS and var level ? level : null);

    /// <summary>
    /// Chooses between what a new check found out and what was known before. An earlier rating counts for more than the facts of a check which brought none.
    /// </summary>
    /// <param name="checkedNow">What the new check found out, or null for nothing.</param>
    /// <param name="knownBefore">What was known before, or null for nothing.</param>
    /// <returns>What to show about the mail, or null when nothing is known.</returns>
    public static MailTrustAssessment? Prefer(MailTrustAssessment? checkedNow, MailTrustAssessment? knownBefore) => checkedNow is { Rating: not null } || knownBefore is null ? checkedNow : knownBefore;
}