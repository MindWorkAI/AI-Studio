using System.Web;

namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// Finds the real address behind a link which a protection service of the organization rewrote.
/// </summary>
/// <remarks>
/// Such a service replaces every link of an incoming mail by one to its own server, which checks the address on the click.
/// The text of the link stays, so without this, each of them would look like a link which names another server than the one it
/// leads to. Only the servers of the known services count: anybody else could hide behind an address in a parameter.
/// </remarks>
public static class MailLinkProtection
{
    /// <summary>
    /// Finds where a link leads once the protection service let it through.
    /// </summary>
    /// <param name="address">The address of the link.</param>
    /// <returns>The address behind it, or the address itself when no known service rewrote it, or when it cannot be read.</returns>
    public static string Unwrap(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri))
            return address;

        var host = uri.Host.ToLowerInvariant();
        var original = host switch
        {
            // Microsoft Defender, e.g., https://eur01.safelinks.protection.outlook.com/?url=https%3A%2F%2Fexample.org
            _ when host.EndsWith(".safelinks.protection.outlook.com", StringComparison.Ordinal) => ReadParameter(uri, "url"),

            // Proofpoint, e.g., https://urldefense.com/v3/__https://example.org__;!!abc$
            "urldefense.com" or "urldefense.us" => ReadBetweenUnderscores(address),

            // Proofpoint before, e.g., https://urldefense.proofpoint.com/v2/url?u=https-3A__example.org
            "urldefense.proofpoint.com" => ReadParameter(uri, "u") is { } encoded ? Uri.UnescapeDataString(encoded.Replace('-', '%').Replace('_', '/')) : null,

            // Barracuda, e.g., https://linkprotect.cudasvc.com/url?a=https%3a%2f%2fexample.org
            "linkprotect.cudasvc.com" => ReadParameter(uri, "a"),

            _ => null,
        };

        return string.IsNullOrWhiteSpace(original) ? address : original;
    }

    private static string? ReadParameter(Uri uri, string name) => HttpUtility.ParseQueryString(uri.Query)[name];

    private static string? ReadBetweenUnderscores(string address)
    {
        const string MARK = "__";
        var start = address.IndexOf(MARK, StringComparison.Ordinal);
        var end = address.LastIndexOf(MARK, StringComparison.Ordinal);
        return start < 0 || end <= start ? null : address[(start + MARK.Length)..end];
    }
}