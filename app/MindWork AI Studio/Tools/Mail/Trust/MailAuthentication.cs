namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// What the mail server of the user found out about where a mail comes from.
/// </summary>
/// <param name="Authenticity">Whether the server confirmed the domain of the sender.</param>
/// <param name="Results">What the server found in detail, e.g., "spf=pass, dkim=pass, dmarc=fail", or empty when AI Studio does not rely on it.</param>
public sealed record MailAuthentication(MailAuthenticity Authenticity, string Results)
{
    /// <summary>
    /// Nothing AI Studio could rely on.
    /// </summary>
    public static readonly MailAuthentication UNKNOWN = new(MailAuthenticity.UNKNOWN, string.Empty);
}