using MimeKit;
using MimeKit.Cryptography;

namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// Reads what the mail server of the user found out about where a mail comes from.
/// </summary>
/// <remarks>
/// AI Studio checks no signature by itself: for that, it would have to ask the Internet for the keys of the sender. It reads
/// what the server wrote into the header Authentication-Results when the mail arrived (RFC 8601).
/// </remarks>
public static class MailAuthenticationReader
{
    private const string PASS = "pass";
    private const string FAIL = "fail";

    /// <summary>
    /// The checks whose results AI Studio passes on, in the order in which servers name them.
    /// </summary>
    private static readonly string[] KNOWN_METHODS = ["spf", "dkim", "dmarc"];

    /// <summary>
    /// Reads how the topmost results of a mail are signed, to learn the pattern of its mailbox.
    /// </summary>
    /// <param name="headers">The header block of the mail.</param>
    /// <returns>The identifier, empty when the results state no server, or null when the mail has no results.</returns>
    public static string? ReadIdentifier(HeaderList headers) => ReadTopmost(headers) is { } results ? MailAuthenticationPattern.IdentifierOf(results.AuthenticationServiceIdentifier) : null;

    /// <summary>
    /// Reads whether the server confirmed the domain of the sender.
    /// </summary>
    /// <param name="headers">The header block of the mail.</param>
    /// <param name="senderDomain">The domain of the sender, as the From header has it.</param>
    /// <param name="pattern">How the server of the mailbox signs its results, or null when nobody knows.</param>
    /// <returns>What the server found out.</returns>
    public static MailAuthentication Read(HeaderList headers, string senderDomain, MailAuthenticationPattern? pattern)
    {
        if (pattern is null || senderDomain.Length is 0 || ReadTopmost(headers) is not { } results)
            return MailAuthentication.UNKNOWN;

        if (!string.Equals(MailAuthenticationPattern.IdentifierOf(results.AuthenticationServiceIdentifier), pattern.Identifier, StringComparison.Ordinal))
            return MailAuthentication.UNKNOWN;

        return new(ReadAuthenticity(results, senderDomain), Describe(results));
    }

    private static MailAuthenticity ReadAuthenticity(AuthenticationResults results, string senderDomain)
    {
        //
        // DMARC answers the question by itself: does the mail come from the domain which the reader sees? A result for
        // another domain belongs to another sender, so it says nothing about this one:
        //
        var dmarc = results.Results.FirstOrDefault(result => IsMethod(result, "dmarc"));
        if (dmarc is not null && (ReadProperty(dmarc, "header", "from") is not { } checkedDomain || AreAligned(checkedDomain, senderDomain)))
        {
            if (Is(dmarc.Result, PASS))
                return MailAuthenticity.CONFIRMED;

            if (Is(dmarc.Result, FAIL))
                return MailAuthenticity.FAILED;
        }

        //
        // Many domains have no rules for DMARC. A valid signature of the same domain proves as much. SPF alone does not,
        // since it checks an address which the reader never sees:
        //
        var isSigned = results.Results.Any(result => IsMethod(result, "dkim") && Is(result.Result, PASS) && ReadSigningDomain(result) is { } signingDomain && AreAligned(signingDomain, senderDomain));
        return isSigned ? MailAuthenticity.CONFIRMED : MailAuthenticity.UNKNOWN;
    }

    private static AuthenticationResults? ReadTopmost(HeaderList headers) =>
        headers.FirstOrDefault(header => header.Id is HeaderId.AuthenticationResults) is { } topmost && AuthenticationResults.TryParse(topmost.RawValue, out var results)
            ? results
            : null;

    /// <summary>
    /// Whether two domains are the same, or one is a part of the other.
    /// </summary>
    /// <remarks>
    /// Stricter than MailDomains.BelongTogether, which does not know every ending under which somebody hands out domains: here,
    /// a mistake would confirm a stranger.
    /// </remarks>
    private static bool AreAligned(string domain, string senderDomain)
    {
        var one = MailDomains.Normalize(domain);
        var other = MailDomains.Normalize(senderDomain);
        if (!one.Contains('.') || !other.Contains('.'))
            return false;

        return string.Equals(one, other, StringComparison.Ordinal) || one.EndsWith($".{other}", StringComparison.Ordinal) || other.EndsWith($".{one}", StringComparison.Ordinal);
    }

    private static string? ReadSigningDomain(AuthenticationMethodResult result) =>
        ReadProperty(result, "header", "d") ?? (ReadProperty(result, "header", "i") is { } identity ? MailDomains.OfAddress(identity) : null);

    private static string? ReadProperty(AuthenticationMethodResult result, string type, string name) =>
        result.Properties.FirstOrDefault(property => Is(property.PropertyType, type) && Is(property.Property, name))?.Value;

    private static string Describe(AuthenticationResults results) => string.Join(", ", KNOWN_METHODS
        .SelectMany(method => results.Results.Where(result => IsMethod(result, method)).Select(result => $"{method}={result.Result}"))
        .Where(result => result.All(character => char.IsAsciiLetter(character) || character is '='))
        .Distinct(StringComparer.OrdinalIgnoreCase));

    private static bool IsMethod(AuthenticationMethodResult result, string method) => Is(result.Method, method);

    private static bool Is(string? value, string expected) => string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);
}