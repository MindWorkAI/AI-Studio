using System.Collections.Frozen;
using System.Text;
using System.Text.RegularExpressions;

using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// Finds the links of a mail which lead to the web, and what their texts claim about where they lead.
/// </summary>
/// <remarks>
/// AI Studio opens none of these links. It only compares what it reads.
/// </remarks>
public static partial class MailLinkReader
{
    /// <summary>
    /// Common endings of domains with more than two letters, to tell the name of a server from the name of a file.
    /// </summary>
    private static readonly FrozenSet<string> LONG_ENDINGS = new[]
    {
        "app", "bank", "biz", "cloud", "com", "dev", "edu", "gov", "info", "int", "net", "online", "org", "shop", "site", "store",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Endings with two letters which a text such as "readme.md" rather uses for a file than for the country.
    /// </summary>
    private static readonly FrozenSet<string> FILE_ENDINGS = new[] { "ai", "md", "ps", "py", "rs", "sh" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Finds the links in the text of a mail.
    /// </summary>
    /// <param name="body">The text, in Markdown or as plain text.</param>
    /// <returns>Each link once, in the order of the text.</returns>
    public static IReadOnlyList<MailLink> Find(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return [];

        MarkdownDocument document;
        try
        {
            document = Markdig.Markdown.Parse(body, Markdown.READING_MARKDOWN_PIPELINE);
        }
        catch (ArgumentException)
        {
            // The parser refuses a text which nests too deeply. The addresses are in there all the same:
            return WebAddress().Matches(body).Select(match => Read(match.Value, string.Empty)).OfType<MailLink>().Distinct().ToList();
        }

        return document.Descendants<Inline>()
            .Select(inline => inline switch
            {
                LinkInline { Url: { } address } link => Read(address, ReadText(link)),
                AutolinkInline autolink => Read(autolink.Url, string.Empty),
                _ => null,
            })
            .OfType<MailLink>()
            .Distinct()
            .ToList();
    }

    private static MailLink? Read(string address, string text) =>
        ReadServer(MailLinkProtection.Unwrap(address)) is { } server ? new(server, ReadNamedServer(text)) : null;

    private static string? ReadServer(string address) =>
        MailLinkTarget.TryCreate(address) is { Kind: MailLinkKind.WEB } target && Uri.TryCreate(target.Address, UriKind.Absolute, out var uri)
            ? MailDomains.Normalize(uri.Host)
            : null;

    /// <summary>
    /// Reads the server which the text of a link names.
    /// </summary>
    /// <remarks>
    /// Either the text contains a whole address, such as "Sign in at https://example.org", or it consists of nothing but the
    /// name of a server. Anything else with a period in it, such as the name of a file, names none.
    /// </remarks>
    private static string ReadNamedServer(string text)
    {
        if (NamedAddress().Match(text) is { Success: true } address)
            return MailDomains.Normalize(address.Groups["server"].Value);

        if (ServerName().Match(text.Trim()) is not { Success: true } name)
            return string.Empty;

        var server = name.Groups["server"].Value;
        var ending = server[(server.LastIndexOf('.') + 1)..];
        var isDomain = LONG_ENDINGS.Contains(ending) || ending.Length is 2 && !FILE_ENDINGS.Contains(ending);
        return isDomain ? MailDomains.Normalize(server) : string.Empty;
    }

    private static string ReadText(ContainerInline link)
    {
        var text = new StringBuilder();
        foreach (var inline in link.Descendants())
            switch (inline)
            {
                case LiteralInline literal:
                    text.Append(literal.Content.AsSpan());
                    break;

                case CodeInline code:
                    text.Append(code.Content);
                    break;

                case HtmlEntityInline entity:
                    text.Append(entity.Transcoded.AsSpan());
                    break;

                case LineBreakInline:
                    text.Append(' ');
                    break;
            }

        return text.ToString();
    }

    [GeneratedRegex(@"https?://[^\s<>()\[\]""]+", RegexOptions.IgnoreCase)]
    private static partial Regex WebAddress();

    [GeneratedRegex(@"(?:https?://|(?<![\p{L}\p{N}.@-])(?=www\.))(?<server>[\p{L}\p{N}-]+(?:\.[\p{L}\p{N}-]+)+)", RegexOptions.IgnoreCase)]
    private static partial Regex NamedAddress();

    [GeneratedRegex(@"^(?<server>[\p{L}\p{N}-]+(?:\.[\p{L}\p{N}-]+)+)(?:/\S*)?$")]
    private static partial Regex ServerName();
}