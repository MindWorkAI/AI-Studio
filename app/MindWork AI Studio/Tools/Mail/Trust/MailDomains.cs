using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// Reads the domain of a mail address or of a link and tells which domains belong to the same owner.
/// </summary>
public static class MailDomains
{
    private const string ENCODED_LABEL_PREFIX = "xn--";

    /// <summary>
    /// The names under which countries hand out domains, e.g., "co" in "example.co.uk".
    /// </summary>
    /// <remarks>
    /// The full list of such endings has thousands of entries and changes every week. AI Studio loads nothing for a check,
    /// so it knows only the common ones. An ending it does not know makes two owners look like one, which costs a warning
    /// sign, but raises no false alarm. Where it would confirm a stranger, MailAuthenticationReader compares by itself.
    /// </remarks>
    private static readonly FrozenSet<string> SECOND_LEVEL_ENDINGS = new[]
    {
        "ac", "co", "com", "edu", "go", "gob", "gouv", "gov", "govt", "gv", "ltd", "mil", "ne", "net", "nhs", "nom", "or", "org", "plc", "sch", "school",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// Reads the domain of a mail address as it was written.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>The domain, or an empty text when the address has none.</returns>
    public static string OfAddress(string address)
    {
        var at = address.LastIndexOf('@');
        return at < 0 ? string.Empty : address[(at + 1)..].Trim().TrimEnd('.');
    }

    /// <summary>
    /// Brings a domain into the form in which it is compared and shown: in Unicode and in lower case.
    /// </summary>
    /// <param name="domain">The domain, e.g., "XN--Mller-KVA.example".</param>
    /// <returns>The domain, e.g., "müller.example".</returns>
    public static string Normalize(string domain) => Decode(domain).ToLowerInvariant();

    /// <summary>
    /// Brings a domain from its form for the Internet into Unicode and leaves the case of its letters as it is.
    /// </summary>
    /// <param name="domain">The domain.</param>
    /// <returns>The domain in Unicode, or as it was when it cannot be decoded.</returns>
    public static string Decode(string domain)
    {
        var trimmedDomain = domain.Trim().TrimEnd('.');
        if (!IsEncoded(trimmedDomain))
            return trimmedDomain;

        try
        {
            return new IdnMapping { AllowUnassigned = true }.GetUnicode(trimmedDomain);
        }
        catch (ArgumentException)
        {
            return trimmedDomain;
        }
    }

    /// <summary>
    /// Writes a domain so that the user can tell it from one which looks the same.
    /// </summary>
    /// <remarks>
    /// With a single Cyrillic letter in it, a domain can read exactly like "bank.example". Only the form for the Internet shows the difference.
    /// </remarks>
    /// <param name="domain">The domain in Unicode.</param>
    /// <returns>The domain, followed by its form for the Internet when it has letters beyond ASCII.</returns>
    public static string Describe(string domain)
    {
        if (Ascii.IsValid(domain))
            return domain;

        try
        {
            return $"{domain} ({new IdnMapping { AllowUnassigned = true }.GetAscii(domain)})";
        }
        catch (ArgumentException)
        {
            return domain;
        }
    }

    /// <summary>
    /// Whether a domain travels in the form for the Internet, which stands for letters beyond ASCII.
    /// </summary>
    /// <param name="domain">The domain.</param>
    public static bool IsEncoded(string domain) => domain.Split('.').Any(label => label.StartsWith(ENCODED_LABEL_PREFIX, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The part of a domain which its owner registered, e.g., "example.co.uk" of "mail.example.co.uk".
    /// </summary>
    /// <param name="domain">The domain.</param>
    /// <returns>The registered domain, in the case in which it was written.</returns>
    public static string OrganizationOf(string domain)
    {
        // A server named by its address, such as 192.0.2.1 or [2001:db8::1], has no parts to leave out:
        if (domain.StartsWith('[') || domain.All(character => char.IsAsciiDigit(character) || character is '.'))
            return domain;

        var labels = domain.Split('.');
        if (labels.Length <= 2)
            return domain;

        var endsWithTwoParts = labels[^1].Length is 2 && SECOND_LEVEL_ENDINGS.Contains(labels[^2].ToLowerInvariant());
        return string.Join('.', labels[^(endsWithTwoParts ? 3 : 2)..]);
    }

    /// <summary>
    /// Whether two domains belong to the same owner, e.g., "mail.example.org" and "example.org".
    /// </summary>
    /// <param name="domain">The one domain.</param>
    /// <param name="otherDomain">The other domain.</param>
    public static bool BelongTogether(string domain, string otherDomain) => string.Equals(OrganizationOf(Normalize(domain)), OrganizationOf(Normalize(otherDomain)), StringComparison.Ordinal);
}