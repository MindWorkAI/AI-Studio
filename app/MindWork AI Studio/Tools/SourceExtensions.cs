using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools;

public static partial class SourceExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(SourceExtensions).Namespace, nameof(SourceExtensions));

    /// <summary>
    /// The scheme of the address a mail leaves as a source, when a mail tool found or read it.
    /// </summary>
    private const string MAIL_SOURCE_SCHEME = "mailbox";

    /// <summary>
    /// The address of the source a mail leaves in a chat.
    /// </summary>
    /// <remarks>
    /// Unique per mail, since the sources of a chat are told apart by their address, see
    /// MergeSources. No browser and no other program can open it. AI Studio itself shows the
    /// mail, see TryReadMailSourceUrl.
    /// </remarks>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <param name="mailId">The id of the mail.</param>
    /// <returns>The address.</returns>
    public static string CreateMailSourceUrl(string mailboxId, string mailId) => $"{MAIL_SOURCE_SCHEME}://{mailboxId}/{mailId}";

    /// <summary>
    /// Reads which mail an address names, see CreateMailSourceUrl.
    /// </summary>
    /// <remarks>
    /// Uri would write the id of the mailbox in lower case, as the name of a server, and the
    /// settings would no longer know it.
    /// </remarks>
    /// <param name="address">The address.</param>
    /// <param name="location">The mail, or the default when the address names none.</param>
    /// <returns>Whether the address names a mail.</returns>
    public static bool TryReadMailSourceUrl(string address, out SourceMailLocation location)
    {
        location = default;
        const string PREFIX = $"{MAIL_SOURCE_SCHEME}://";

        var trimmedAddress = address.Trim();
        if (!trimmedAddress.StartsWith(PREFIX, StringComparison.OrdinalIgnoreCase))
            return false;

        if (trimmedAddress[PREFIX.Length..].Split('/') is not [{ Length: > 0 } mailboxId, { Length: > 0 } mailId])
            return false;

        location = new(mailboxId, mailId);
        return true;
    }

    /// <summary>
    /// The address of the source a file on this computer leaves in a chat, e.g., a file a search found.
    /// </summary>
    /// <remarks>
    /// The list of sources opens such a source with the program the system uses for the file, and
    /// TryGetDocumentLocation reads the path back from it. The address escapes what means something in
    /// an address, such as # or %, so that a file named "Offer #2.pdf" keeps its whole name instead of
    /// losing its end to a page.<br/><br/>
    /// Uri escapes # and ? of a path by itself, but takes a % for the start of an escaped character, so
    /// a file named "100%41.pdf" would come back as "100A.pdf". This is why the % is escaped first.
    /// </remarks>
    /// <param name="path">The full path of the file.</param>
    /// <returns>The address.</returns>
    public static string CreateFileSourceUrl(string path) => new Uri(Path.GetFullPath(path).Replace("%", "%25", StringComparison.Ordinal)).AbsoluteUri;

    /// <param name="source">The source.</param>
    extension(ISource source)
    {
        /// <summary>
        /// Whether a source names a mail in one of the mailboxes of the user.
        /// </summary>
        /// <returns>True for a mail, which only AI Studio can show by its address.</returns>
        public bool IsMailSource() =>
            Uri.TryCreate(source.URL.Trim(), UriKind.Absolute, out var address) && address.Scheme.Equals(MAIL_SOURCE_SCHEME, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Reads which mail a source names.
        /// </summary>
        /// <param name="location">The mail, or the default when the source names none.</param>
        /// <returns>Whether the source names a mail.</returns>
        public bool TryGetMailLocation(out SourceMailLocation location) => TryReadMailSourceUrl(source.URL, out location);

        /// <summary>
        /// Whether no browser and no other program can open a source by its address: a mail, or the
        /// passage of a data source whose path names nothing to open, see CreateRetrievalSourceUrl.
        /// </summary>
        /// <returns>True for a source which is named as text, without a link.</returns>
        public bool HasNoLink() =>
            Uri.TryCreate(source.URL.Trim(), UriKind.Absolute, out var address)
            && (address.Scheme.Equals(MAIL_SOURCE_SCHEME, StringComparison.OrdinalIgnoreCase) || address.Scheme.Equals(RETRIEVAL_SOURCE_SCHEME, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Reads which document a source names, and which page of it.
        /// </summary>
        /// <remarks>
        /// Only a source which names a file has such a location; a web source is opened by the browser
        /// and never asks. The page rides in the fragment of the link as `page=N`, which is what the PDF
        /// open parameters call for. A chat written before v26.9.1 carries `chunk=N` instead, which names
        /// nothing a program could be sent to: such a source keeps its document and loses only the page.
        /// </remarks>
        /// <param name="location">The document and its page, or the default when the source names no file.</param>
        /// <returns>Whether the source names a file.</returns>
        public bool TryGetDocumentLocation(out SourceDocumentLocation location)
        {
            location = default;
            if (string.IsNullOrWhiteSpace(source.URL))
                return false;

            var cleanedUrl = source.URL.Trim().Replace("\r", string.Empty).Replace("\n", string.Empty);
            if (!Uri.TryCreate(cleanedUrl, UriKind.Absolute, out var absoluteUri) || !absoluteUri.IsFile)
                return false;

            //
            // The link was made from a path of this system, so reading it back gives that path again --
            // percent-encoded spaces and umlauts included, and with the separators this system uses.
            // LocalPath decodes everything but an escaped %, so that one is decoded here, e.g., for a
            // file named "100%41.pdf", see CreateFileSourceUrl:
            //
            var path = Uri.UnescapeDataString(absoluteUri.LocalPath);
            if (string.IsNullOrWhiteSpace(path))
                return false;

            location = new(path, ReadPageFromFragment(absoluteUri.Fragment));
            return true;
        }
    }

    /// <summary>
    /// The scheme of the address a passage of a data source leaves as a source, when its path is nothing a program can open.
    /// </summary>
    private const string RETRIEVAL_SOURCE_SCHEME = "retrieval";

    /// <summary>
    /// The address of the source a passage of a data source leaves in a chat, when its path is
    /// nothing a program can open, e.g., a path which only the ERI server knows.
    /// </summary>
    /// <remarks>
    /// Made from the name and the path the data source gave, so that the passages of one document
    /// gather under one source, see MergeSources. The host is the same for all of them, since the
    /// identity of an address writes its host in lower case. Nothing can open it, see HasNoLink.
    /// </remarks>
    /// <param name="name">The name of the content, e.g., the document.</param>
    /// <param name="path">The path the data source gave, which may be empty.</param>
    /// <returns>The address.</returns>
    public static string CreateRetrievalSourceUrl(string name, string path) => $"{RETRIEVAL_SOURCE_SCHEME}://context/{Uri.EscapeDataString(name)}/{Uri.EscapeDataString(path)}";

    private static void AppendMarkdownLink(StringBuilder sb, string title, string url)
    {
        sb.Append('[');
        sb.Append(EscapeMarkdownLinkText(title));
        sb.Append("](<");
        sb.Append(NormalizeLinkDestination(url));
        sb.Append(">)");
    }

    private static string EscapeMarkdownLinkText(string text)
    {
        return text
            .Replace(@"\", @"\\")
            .Replace("[", @"\[")
            .Replace("]", @"\]")
            .Replace("\r", " ")
            .Replace("\n", " ");
    }

    private static string NormalizeLinkDestination(string url)
    {
        var normalized = url.Trim().Replace("\r", string.Empty).Replace("\n", string.Empty);
        normalized = TryUnwrapMarkdownLink(normalized);

        if (Uri.TryCreate(normalized, UriKind.Absolute, out var absoluteUri))
            return absoluteUri.GetComponents(UriComponents.AbsoluteUri, UriFormat.UriEscaped);

        var sb = new StringBuilder(normalized.Length);
        foreach (var c in normalized)
        {
            if (IsSafeUrlCharacter(c))
            {
                sb.Append(c);
                continue;
            }

            sb.Append(Uri.EscapeDataString(c.ToString()));
        }

        return sb.ToString();
    }

    private static string TryUnwrapMarkdownLink(string value)
    {
        var match = MarkdownLinkWithOptionalSuffix().Match(value);
        if (!match.Success)
            return value;

        var label = match.Groups["label"].Value;
        var url = match.Groups["url"].Value;
        var suffix = match.Groups["suffix"].Value;
        if (string.IsNullOrEmpty(suffix))
            return url;

        if (Uri.TryCreate(label, UriKind.Absolute, out var labelUri) &&
            Uri.TryCreate(url, UriKind.Absolute, out var urlUri) &&
            Uri.Compare(labelUri, urlUri, UriComponents.AbsoluteUri, UriFormat.SafeUnescaped, StringComparison.OrdinalIgnoreCase) == 0)
            return url + suffix;

        return value;
    }

    private static bool IsSafeUrlCharacter(char c)
    {
        if (char.IsAsciiLetterOrDigit(c))
            return true;

        return c is '-' or '.' or '_' or '~' or ':' or '/' or '?' or '#' or '[' or ']' or '@' or '!' or '$' or '&' or '\'' or '(' or ')' or '*' or '+' or ',' or ';' or '=';
    }
    
    /// <param name="sources">The list of sources.</param>
    extension(IList<Source> sources)
    {
        /// <summary>
        /// Sorts a list of sources into the groups it is shown in, and numbers them.
        /// </summary>
        /// <remarks>
        /// The order of the groups and the running number are what a reader follows, and they have to
        /// be the same wherever the list appears: in the chat, in an exported document, and in the
        /// clipboard. This is why both the chat and the Markdown below ask here instead of sorting the
        /// list themselves.
        /// </remarks>
        /// <returns>The groups which have sources, in the order they are shown; empty when there are none.</returns>
        public IReadOnlyList<SourceGroup> GroupSources()
        {
            var llmSources = new List<Source>();
            var toolSources = new List<Source>();
            var ragSources = new List<Source>();
            foreach (var source in sources)
            {
                switch (source.Origin)
                {
                    case SourceOrigin.LLM:
                        llmSources.Add(source);
                        break;

                    case SourceOrigin.TOOL:
                        toolSources.Add(source);
                        break;

                    case SourceOrigin.RAG:
                        ragSources.Add(source);
                        break;
                }
            }

            var groups = new List<SourceGroup>(3);
            var sourceNum = 0;
            AddGroup(groups, TB("Sources provided by the AI"), llmSources, ref sourceNum);
            AddGroup(groups, TB("Sources used by tools"), toolSources, ref sourceNum);
            AddGroup(groups, TB("Sources provided by the data providers"), ragSources, ref sourceNum);
            return groups;
        }

        /// <summary>
        /// Converts a list of sources to a markdown-formatted string.
        /// </summary>
        /// <remarks>
        /// Below the title of a source with a bibliographic reference follows its citation. The title may name the parts
        /// which the AI read, while the citation holds the title alone.
        /// </remarks>
        /// <param name="keepPageAnchors">Whether a link into a local file may name its page; see the method below.</param>
        /// <returns>A markdown-formatted string representing the sources.</returns>
        public string ToMarkdown(bool keepPageAnchors = true)
        {
            var sb = new StringBuilder();
            foreach (var group in sources.GroupSources())
            {
                if (sb.Length > 0)
                    sb.AppendLineLF();

                sb.Append("## ");
                sb.AppendLineLF(group.Heading);

                foreach (var numberedSource in group.Sources)
                {
                    sb.Append($"- [{numberedSource.Number}] ");

                    // A link to a mail, or to what only a data source knows, would lead nowhere in a document or in the clipboard, so it is named only:
                    if (numberedSource.Source.HasNoLink())
                        sb.Append(EscapeMarkdownLinkText(numberedSource.Source.Title));
                    else
                        AppendMarkdownLink(sb, numberedSource.Source.Title, keepPageAnchors ? numberedSource.Source.URL : WithoutPageAnchor(numberedSource.Source.URL));

                    // The two spaces end the line, so that the citation follows below the title, within the same entry:
                    if (numberedSource.Source.Reference?.ToCitationMarkdown() is { Length: > 0 } citation)
                        sb.AppendLineLF("  ").Append("  ").Append(citation);

                    sb.AppendLineLF();
                }
            }

            return sb.ToString();
        }

        /// <summary>
        /// Converts a list of sources to a markdown-formatted string, headed by a title of its own.
        /// </summary>
        /// <remarks>
        /// The chat shows the sources in a box below the answer, so the reader sees where the one ends
        /// and the others begin. An exported document is one text: without a heading of its own, the
        /// source list would read like one more section the model wrote. This is why the export asks
        /// for this and the chat does not.
        /// </remarks>
        /// <param name="keepPageAnchors">Whether a link into a local file may name its page.</param>
        /// <returns>A markdown-formatted string representing the sources, or an empty string when there are none.</returns>
        public string ToExportMarkdown(bool keepPageAnchors = true)
        {
            var sourcesMarkdown = sources.ToMarkdown(keepPageAnchors);
            if (string.IsNullOrWhiteSpace(sourcesMarkdown))
                return string.Empty;

            return $"# {TB("Sources")}\n\n{sourcesMarkdown}";
        }

        /// <summary>
        /// Merges a list of added sources into an existing list of sources, avoiding duplicates based on normalized URLs.
        /// </summary>
        /// <remarks>
        /// A source which is already there keeps its place, its title, and its origin, since the text of the answer may
        /// name its number. Only its bibliographic reference learns what it did not know yet: a search for papers does not
        /// know the license which reading one of them tells, and a model may name a paper before any tool finds it. The
        /// entry is replaced then, never changed, as the user interface may be reading it.
        /// </remarks>
        /// <param name="addedSources">The list of sources to add.</param>
        public void MergeSources(IEnumerable<ISource> addedSources)
        {
            var indexesByIdentity = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var index = 0; index < sources.Count; index++)
                indexesByIdentity.TryAdd(GetSourceIdentity(sources[index].URL), index);

            foreach (var addedSource in addedSources.Cast<Source>())
            {
                var identity = GetSourceIdentity(addedSource.URL);
                if (indexesByIdentity.TryAdd(identity, sources.Count))
                {
                    sources.Add(addedSource);
                    continue;
                }

                if (addedSource.Reference is not { } addedReference)
                    continue;

                var knownIndex = indexesByIdentity[identity];
                var knownSource = sources[knownIndex];
                sources[knownIndex] = knownSource with { Reference = knownSource.Reference?.CompleteWith(addedReference) ?? addedReference };
            }
        }
    }

    private static void AddGroup(ICollection<SourceGroup> groups, string heading, IReadOnlyList<Source> sources, ref int sourceNum)
    {
        if (sources.Count == 0)
            return;

        var numberedSources = new List<NumberedSource>(sources.Count);
        foreach (var source in sources)
            numberedSources.Add(new(++sourceNum, source));

        groups.Add(new(heading, numberedSources));
    }

    /// <summary>
    /// Takes the page off a link into a local file, for a reader which cannot follow it.
    /// </summary>
    /// <remarks>
    /// Everything a local link carries in its fragment is dropped, not only a page: a chunk is no
    /// use to any reader either, and what breaks such a link is the fragment itself rather than what
    /// stands in it. A web address keeps its fragment untouched, because there the fragment is part
    /// of the address and naming a section of a page is exactly what it is for.
    /// </remarks>
    /// <param name="url">The link of the source.</param>
    /// <returns>The link without its fragment, or the link itself when it carries none.</returns>
    private static string WithoutPageAnchor(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return url;

        var cleanedUrl = url.Trim().Replace("\r", string.Empty).Replace("\n", string.Empty);
        if (!Uri.TryCreate(cleanedUrl, UriKind.Absolute, out var absoluteUri) || !absoluteUri.IsFile || absoluteUri.Fragment.Length == 0)
            return url;

        return absoluteUri.GetComponents(UriComponents.AbsoluteUri & ~UriComponents.Fragment, UriFormat.UriEscaped);
    }

    private static int? ReadPageFromFragment(string fragment)
    {
        const string PAGE_PARAMETER = "page=";
        foreach (var parameter in fragment.TrimStart('#').Split('&', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!parameter.StartsWith(PAGE_PARAMETER, StringComparison.OrdinalIgnoreCase))
                continue;

            if (int.TryParse(parameter.AsSpan(PAGE_PARAMETER.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var pageNumber) && pageNumber > 0)
                return pageNumber;
        }

        return null;
    }

    /// <summary>
    /// What tells two sources apart: the address without its fragment.
    /// </summary>
    /// <remarks>
    /// The passages of an answer are matched to their sources by the same identity, see
    /// SourcePassageExtensions.GetPassagesOf, so a source and its passages always agree.
    /// </remarks>
    /// <param name="url">The address of a source.</param>
    /// <returns>The identity of the source.</returns>
    internal static string GetSourceIdentity(string url)
    {
        var cleanedUrl = url.Trim().Replace("\r", string.Empty).Replace("\n", string.Empty);
        if (!Uri.TryCreate(cleanedUrl, UriKind.Absolute, out var absoluteUri))
            return cleanedUrl;

        var normalizedUri = new UriBuilder(absoluteUri)
        {
            Scheme = absoluteUri.Scheme.ToLowerInvariant(),
            Host = absoluteUri.IdnHost.TrimEnd('.').ToLowerInvariant(),
            Port = absoluteUri.IsDefaultPort ? -1 : absoluteUri.Port,
            Fragment = string.Empty,
        };
        return normalizedUri.Uri.GetComponents(UriComponents.AbsoluteUri, UriFormat.UriEscaped);
    }

    [GeneratedRegex(@"^\[(?<label>[^\]]+)\]\((?<url>[^)\r\n]+)\)(?<suffix>.*)$")]
    private static partial Regex MarkdownLinkWithOptionalSuffix();
}
