using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools;

/// <summary>
/// Writes a bibliographic reference as a citation in the order of APA: authors (year). Title. Where it is.
/// </summary>
/// <remarks>
/// The list of sources, the clipboard, and every export ask here, so that a citation reads the same everywhere. The names
/// stand as the database wrote them. A citation names first what the AI could read, i.e., the preprint with its version.
/// What a journal published from it may differ, so it only follows after "Published in:".<br/><br/>
///
/// A reference may come from a chat which somebody else wrote. So it leads only to the web, and a DOI only to doi.org.
/// </remarks>
public static partial class BibliographicReferenceFormatter
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(BibliographicReferenceFormatter).Namespace, nameof(BibliographicReferenceFormatter));

    /// <summary>
    /// How many authors a citation names before it says "et al."
    /// </summary>
    private const int MAX_NAMED_AUTHORS = 10;

    /// <summary>
    /// What may stand unencoded in the address of a DOI.
    /// </summary>
    private const string SAFE_DOI_CHARACTERS = "-._~/:;,()!*'=@$&";

    /// <param name="reference">The reference.</param>
    extension(BibliographicReference reference)
    {
        /// <summary>
        /// Writes the citation the way it belongs into a list of references, so without the license.
        /// </summary>
        /// <returns>The parts of the citation in their order; empty when the reference says nothing.</returns>
        public IReadOnlyList<BibliographicReferencePart> ToCitation()
        {
            var text = new StringBuilder();
            var authors = NameAuthors(reference);
            var title = ToSingleLine(reference.Title);
            var year = reference.Year is { } knownYear ? $"({knownYear.ToString(CultureInfo.InvariantCulture)})" : string.Empty;
            if (authors.Length > 0)
            {
                AppendSentence(text, authors, year);
                AppendSentence(text, title);
            }
            else
                AppendSentence(text, title, year);

            // Neither of these two is translated: databases and lists of references in any language use them.
            var kind = reference.Type is BibliographicReferenceType.PREPRINT ? "Preprint" : string.Empty;
            var arxivId = ToSingleLine(reference.ArxivId);
            var version = ToSingleLine(reference.Version);
            var arxiv = arxivId.Length is 0 ? string.Empty : $"arXiv:{arxivId}{(version.Length is 0 ? string.Empty : $"v{version}")}";
            AppendSentence(text, kind.Length > 0 && arxiv.Length > 0 ? $"{kind}, {arxiv}" : kind + arxiv);

            var venue = ToSingleLine(reference.Venue);
            var doiAddress = ToDoiAddress(reference.Doi);
            if (venue.Length > 0)
                AppendSentence(text, TB("Published in:"), venue);

            if (doiAddress is null)
                return text.Length is 0 ? [] : [new(text.ToString())];

            if (venue.Length is 0)
                AppendWords(text, TB("Published at:"));

            return [new(text.Append(' ').ToString()), new(doiAddress, doiAddress)];
        }

        /// <summary>
        /// Writes the citation, followed by the license when it is known.
        /// </summary>
        /// <returns>The parts of the citation in their order; empty when the reference says nothing.</returns>
        public IReadOnlyList<BibliographicReferencePart> ToCitationWithLicense()
        {
            var citation = reference.ToCitation();
            if (citation.Count is 0 || ToLicense(reference.License) is not { } license)
                return citation;

            return [..citation, new(" "), license];
        }

        /// <summary>
        /// Writes the citation as plain text, e.g., for the clipboard.
        /// </summary>
        /// <returns>The citation without the license, or an empty string when the reference says nothing.</returns>
        public string ToCitationText() => string.Concat(reference.ToCitation().Select(part => part.Text));

        /// <summary>
        /// Writes the citation as one line of Markdown, followed by the license when it is known.
        /// </summary>
        /// <returns>The line, or an empty string when the reference says nothing.</returns>
        public string ToCitationMarkdown() => string.Concat(reference.ToCitationWithLicense().Select(ToMarkdown));
    }

    private static string ToMarkdown(BibliographicReferencePart part)
    {
        if (part.Address is null)
            return Markdown.EscapeProse(part.Text);

        return part.Text == part.Address ? $"<{part.Address}>" : $"[{Markdown.EscapeProse(part.Text)}](<{part.Address}>)";
    }

    private static string NameAuthors(BibliographicReference reference)
    {
        List<string> names = [..reference.Authors.Select(ToSingleLine).Where(name => name.Length > 0).Take(MAX_NAMED_AUTHORS)];
        if (names.Count is 0)
            return string.Empty;

        var areThereMore = Math.Max(reference.AuthorCount, reference.Authors.Count) > names.Count;
        return $"{string.Join(", ", names)}{(areThereMore ? " et al." : string.Empty)}";
    }

    /// <summary>
    /// Appends words as a sentence, which ends with a period unless the words bring their own end, such as a question mark.
    /// </summary>
    private static void AppendSentence(StringBuilder text, params ReadOnlySpan<string> words)
    {
        var lengthBefore = text.Length;
        foreach (var word in words)
            AppendWords(text, word);

        if (text.Length > lengthBefore && text[^1] is not ('.' or '?' or '!' or '…' or '。' or '？' or '！'))
            text.Append('.');
    }

    private static void AppendWords(StringBuilder text, string words)
    {
        if (words.Length is 0)
            return;

        if (text.Length > 0)
            text.Append(' ');

        text.Append(words);
    }

    private static string ToSingleLine(string? text) => string.IsNullOrWhiteSpace(text) ? string.Empty : WhitespaceRegex().Replace(text, " ").Trim();

    /// <summary>
    /// Returns the address which leads from a DOI to what it names, or null when the text is none.
    /// </summary>
    private static string? ToDoiAddress(string? doi)
    {
        var name = doi?.Trim() ?? string.Empty;
        if (!DoiRegex().IsMatch(name))
            return null;

        var address = new StringBuilder("https://doi.org/");
        foreach (var rune in name.EnumerateRunes())
        {
            if (rune.IsAscii && (char.IsAsciiLetterOrDigit((char)rune.Value) || SAFE_DOI_CHARACTERS.Contains((char)rune.Value)))
                address.Append((char)rune.Value);
            else
                address.Append(Uri.EscapeDataString(rune.ToString()));
        }

        return address.ToString();
    }

    /// <summary>
    /// Returns a license as a link, under the short name everybody knows it by.
    /// </summary>
    /// <remarks>
    /// The name comes from the address alone, so it can never promise more than the page it leads to. None of the names is
    /// translated.
    /// </remarks>
    private static BibliographicReferencePart? ToLicense(string? license)
    {
        if (!Uri.TryCreate(license?.Trim(), UriKind.Absolute, out var address) || (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps))
            return null;

        return new(NameLicense(address), address.AbsoluteUri);
    }

    private static string NameLicense(Uri address)
    {
        var isWholeAddress = address is { Query.Length: 0, Fragment.Length: 0, IsDefaultPort: true };
        if (isWholeAddress && address.Host is "creativecommons.org")
        {
            if (CreativeCommonsLicenseRegex().Match(address.AbsolutePath) is { Success: true } license)
                return $"CC {license.Groups["terms"].Value.ToUpperInvariant()} {license.Groups["version"].Value}";

            if (CreativeCommonsZeroRegex().Match(address.AbsolutePath) is { Success: true } zero)
                return $"CC0 {zero.Groups["version"].Value}";
        }

        if (isWholeAddress && address.Host is "arxiv.org" && address.AbsolutePath.StartsWith("/licenses/nonexclusive-distrib/", StringComparison.Ordinal))
            return "arXiv.org perpetual non-exclusive license";

        return address.AbsoluteUri;
    }

    [GeneratedRegex(@"[\s\p{Cc}]+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"\A10\.[0-9]{4,9}(?:\.[0-9]+)*/\S+\z")]
    private static partial Regex DoiRegex();

    [GeneratedRegex(@"\A/licenses/(?<terms>by(?:-nc)?(?:-nd|-sa)?)/(?<version>[0-9]\.[0-9])/?\z")]
    private static partial Regex CreativeCommonsLicenseRegex();

    [GeneratedRegex(@"\A/publicdomain/zero/(?<version>[0-9]\.[0-9])/?\z")]
    private static partial Regex CreativeCommonsZeroRegex();
}