namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// How good the level of a mail can be at best, going by what AI Studio found out by itself and by the signs a model found in the content.
/// </summary>
/// <remarks>
/// A model reads the mail, and whoever wrote the mail may try to talk the model round. So the model may always judge a mail
/// worse than the facts do, but never better. The same holds for the signs it found itself, since models tend to list them
/// and then to choose a harmless level all the same.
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

    /// <summary>
    /// The best level which the signs in the content of a mail allow.
    /// </summary>
    /// <remarks>
    /// A stranger who demands something and also presses or tempts the recipient is the pattern of nearly every fraud, while each
    /// half of it alone is common among honest mails. Somebody the user knows may well be in a hurry, see IsSenderKnown.
    /// </remarks>
    /// <param name="signs">The signs a model found.</param>
    /// <param name="facts">What AI Studio found out by itself.</param>
    public static MailTrustLevel BestLevelFor(IReadOnlyCollection<MailContentSign> signs, MailTrustFacts facts)
    {
        var groups = signs.Select(sign => sign.Group).ToHashSet();
        if (groups.Contains(MailContentSignGroup.DECEPTION))
            return MailTrustLevel.SUSPICIOUS;

        return !facts.IsSenderKnown && groups.Contains(MailContentSignGroup.DEMAND) && groups.Contains(MailContentSignGroup.PRESSURE) ? MailTrustLevel.SUSPICIOUS : MailTrustLevel.NO_WARNING_SIGNS;
    }
}