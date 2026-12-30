using System.Globalization;
using System.Text;

namespace AIStudio.Tools.Mail;

/// <summary>
/// Where a link of a mail leads, as the user sees it before they follow it.
/// </summary>
/// <remarks>
/// Whoever wrote the mail chose the text of the link, so only the address tells where it leads. The
/// address here is both what the user sees and what gets opened: written out anew, so that nothing in
/// it can look like something else, e.g., a letter of another script in the name of a server.
/// </remarks>
/// <param name="Kind">What the link leads to.</param>
/// <param name="Name">The part of the address which counts: the server, the recipients, or the number.</param>
/// <param name="Address">The whole address.</param>
public sealed record MailLinkTarget(MailLinkKind Kind, string Name, string Address)
{
    /// <summary>
    /// Reads the address of a link.
    /// </summary>
    /// <param name="address">The address as the mail has it.</param>
    /// <returns>Where the link leads, or null when nobody can tell.</returns>
    public static MailLinkTarget? TryCreate(string address)
    {
        var schemeEnd = address.IndexOf(':');
        if (schemeEnd < 0)
            return null;

        var scheme = address[..schemeEnd].ToLowerInvariant();
        var rest = address[(schemeEnd + 1)..];
        return scheme switch
        {
            "http" or "https" => TryCreateForWeb(address),
            "mailto" => TryCreateWithoutServer(MailLinkKind.MAIL, scheme, rest),
            "tel" => TryCreateWithoutServer(MailLinkKind.PHONE, scheme, rest),

            _ => null,
        };
    }

    /// <remarks>
    /// The name of the server comes in its ASCII form, so that one which only looks like a known one,
    /// with a Cyrillic letter in it, say, shows a name nobody mistakes for it. For a few names, .NET
    /// has no such form: it throws, or returns them as written.
    /// </remarks>
    private static MailLinkTarget? TryCreateForWeb(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri))
            return null;

        string server;
        try
        {
            server = uri.IdnHost;
        }
        catch (UriFormatException)
        {
            return null;
        }

        if (server.Length is 0 || !server.All(char.IsAscii))
            return null;

        // An address of the sixth version of the Internet protocol stands in brackets, which IdnHost leaves out:
        if (uri.HostNameType is UriHostNameType.IPv6)
            server = $"[{server}]";

        var userInfo = uri.UserInfo.Length > 0 ? $"{uri.UserInfo}@" : string.Empty;
        var port = uri.IsDefaultPort ? string.Empty : $":{uri.Port}";
        return new(MailLinkKind.WEB, $"{server}{port}", $"{uri.Scheme}://{userInfo}{server}{port}{uri.PathAndQuery}{uri.Fragment}");
    }

    /// <remarks>
    /// The class Uri refuses a link to several recipients, so this reads the address by itself. The
    /// name loses the characters which only change how others look, e.g., one which turns the
    /// direction of the text.
    /// </remarks>
    private static MailLinkTarget? TryCreateWithoutServer(MailLinkKind kind, string scheme, string rest)
    {
        var name = new StringBuilder();
        foreach (var character in Uri.UnescapeDataString(rest.Split('?')[0]))
            if (char.GetUnicodeCategory(character) is not UnicodeCategory.Format)
                name.Append(character);

        var readableName = MailTextNormalization.NormalizeHeaderValue(name.ToString());
        if (readableName.Length is 0)
            return null;

        var address = new StringBuilder(scheme).Append(':');
        foreach (var character in rest.EnumerateRunes())
            if (character.Value is > ' ' and < '\u007F')
                address.Append(character.ToString());
            else
                address.Append(Uri.EscapeDataString(character.ToString()));

        return new(kind, readableName, address.ToString());
    }
}