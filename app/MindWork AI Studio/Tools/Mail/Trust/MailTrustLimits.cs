namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// How good the level of a mail can be at best, going by what AI Studio found out by itself.
/// </summary>
/// <remarks>
/// A model reads the mail, and whoever wrote the mail may try to talk the model round. So the model may always judge a mail
/// worse than the facts do, but never better.
/// </remarks>
public static class MailTrustLimits
{
    /// <summary>
    /// The level of a mail, from what a model thinks of it and what the facts allow.
    /// </summary>
    /// <param name="rating">What the model thinks.</param>
    /// <param name="facts">What AI Studio found out by itself.</param>
    /// <returns>The worse one of both.</returns>
    public static MailTrustLevel Apply(MailTrustLevel rating, MailTrustFacts facts)
    {
        var bestLevel = BestLevelFor(facts);
        return rating > bestLevel ? rating : bestLevel;
    }

    /// <summary>
    /// The best level which the facts allow.
    /// </summary>
    /// <param name="facts">What AI Studio found out by itself.</param>
    public static MailTrustLevel BestLevelFor(MailTrustFacts facts)
    {
        var warnings = facts.Warnings.ToList();
        if (warnings.Any(signal => signal.Kind.Weight is MailTrustSignalWeight.IMITATION))
            return MailTrustLevel.SUSPICIOUS;

        return facts.Authenticity switch
        {
            MailAuthenticity.FAILED => warnings.Count > 0 ? MailTrustLevel.SUSPICIOUS : MailTrustLevel.UNCLEAR,
            MailAuthenticity.CONFIRMED when facts.WroteToSender is true && warnings.Count is 0 && !facts.IsEncrypted => MailTrustLevel.NO_WARNING_SIGNS,
            MailAuthenticity.CONFIRMED => MailTrustLevel.HARDLY_ANY_WARNING_SIGNS,

            // Internal mails often carry no result at all, so somebody the user writes to is not unclear because of it:
            _ when facts.WroteToSender is true => MailTrustLevel.HARDLY_ANY_WARNING_SIGNS,
            _ => MailTrustLevel.UNCLEAR,
        };
    }
}