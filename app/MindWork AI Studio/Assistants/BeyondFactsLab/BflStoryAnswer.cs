using System.Text.RegularExpressions;

namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// Reads the answers of the requests of the window "Another reality" of the BeyondFacts Lab: a perspective, a scene,
/// and the text the search for literature found.
/// </summary>
/// <remarks>
/// The reader is strict, like BflMarkdownSections: it takes off what models often put around an answer, such as a code
/// block or quotation marks, but never guesses what an answer could mean. An answer it cannot read counts as none.
/// </remarks>
public static partial class BflStoryAnswer
{
    /// <summary>
    /// The answer of the search for literature when it found no suitable text, see Prompts/stories/literature.md.
    /// </summary>
    public const string NO_SOURCE = "Keine Quelle";

    /// <summary>
    /// The answer of the request for a scene when it cannot write one within its rules, see Prompts/stories/scene.md.
    /// </summary>
    public const string NO_SCENE = "Keine Szene";

    /// <summary>
    /// What the search for literature writes into the section of the quotation when it quotes nothing.
    /// </summary>
    public const string NO_QUOTE = "Kein Zitat";

    private const string AUTHOR_KEY = "AUTHOR";
    private const string WORK_KEY = "WORK";
    private const string URL_KEY = "URL";
    private const string STORY_KEY = "STORY";
    private const string QUOTE_KEY = "QUOTE";

    /// <summary>
    /// The characters which models put around a short answer, such as quotation marks and the marks of bold text.
    /// </summary>
    private static readonly char[] ENCLOSING_CHARACTERS = ['"', '\'', '„', '“', '”', '‚', '‘', '’', '«', '»', '‹', '›', '*', '_', '`'];

    /// <summary>
    /// Reads the perspective the model suggested.
    /// </summary>
    /// <param name="answer">The answer of the model.</param>
    /// <returns>The perspective in one line; empty when the answer holds more than one line, or is too long.</returns>
    public static string ReadPerspective(string answer)
    {
        var lines = BflResultText.Read(answer).Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).ToList();
        if (lines.Count is not 1)
            return string.Empty;

        var perspective = Bare(lines[0].TrimStart('-', '•', ' '));
        return perspective.Length > BflStory.MAX_PERSPECTIVE_CHARACTERS ? string.Empty : perspective;
    }

    /// <summary>
    /// Reads the scene the model wrote.
    /// </summary>
    /// <param name="answer">The answer of the model.</param>
    /// <returns>The scene, limited to BflStory.MAX_TEXT_CHARACTERS; empty when the model wrote nothing, or declined.</returns>
    public static string ReadScene(string answer) => Declines(answer, NO_SCENE) ? string.Empty : Limited(BflResultText.Read(answer));

    /// <summary>
    /// Reads the text the search for literature found, with its sections "## [AUTHOR]", "## [WORK]", "## [URL]",
    /// "## [STORY]", and "## [QUOTE]".
    /// </summary>
    /// <remarks>
    /// The quotation is optional. Every other section must be there once and hold text; the address must be a complete
    /// address of a web page.
    /// </remarks>
    /// <param name="answer">The answer of the agent.</param>
    /// <returns>What the agent found; null when it found nothing, or when its answer misses a part.</returns>
    public static BflLiteratureAnswer? ReadLiterature(string answer)
    {
        if (Declines(answer, NO_SOURCE))
            return null;

        var sections = BflMarkdownSections.Split(answer);
        if (sections.GroupBy(section => section.Key, StringComparer.Ordinal).Any(group => group.Count() > 1))
            return null;

        var texts = sections.ToDictionary(section => section.Key, section => section.Text, StringComparer.Ordinal);
        var author = OneLine(texts.GetValueOrDefault(AUTHOR_KEY, string.Empty));
        var work = OneLine(texts.GetValueOrDefault(WORK_KEY, string.Empty));
        var url = Address(texts.GetValueOrDefault(URL_KEY, string.Empty));
        var story = Limited(texts.GetValueOrDefault(STORY_KEY, string.Empty));
        var quote = Unenclosed(OneLine(texts.GetValueOrDefault(QUOTE_KEY, string.Empty)));
        if (Declines(quote, NO_QUOTE))
            quote = string.Empty;

        if (author.Length is 0 || work.Length is 0 || url.Length is 0 || story.Length is 0)
            return null;

        return new BflLiteratureAnswer(author, work, url, story, quote);
    }

    /// <summary>
    /// Tells whether an answer is nothing but a fixed answer which declines, such as NO_SOURCE.
    /// </summary>
    /// <param name="answer">The answer of the model.</param>
    /// <param name="decline">The fixed answer.</param>
    public static bool Declines(string answer, string decline) => string.Equals(Bare(BflResultText.Read(answer)), decline, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Limits the text of a story to BflStory.MAX_TEXT_CHARACTERS, at the end of a sentence where possible, or else
    /// with an ellipsis.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text, without spaces around it.</returns>
    public static string Limited(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length <= BflStory.MAX_TEXT_CHARACTERS)
            return trimmed;

        // One character less, so that the ellipsis fits:
        var cut = trimmed[..(BflStory.MAX_TEXT_CHARACTERS - 1)];
        if (char.IsHighSurrogate(cut[^1]))
            cut = cut[..^1];

        var sentenceEnd = cut.LastIndexOfAny(['.', '!', '?', '…']);
        return sentenceEnd >= BflStory.MAX_TEXT_CHARACTERS / 2 ? cut[..(sentenceEnd + 1)] : $"{cut.TrimEnd()}…";
    }

    /// <summary>
    /// Reads the address of a page, which some models write as a link in angle brackets or as a Markdown link.
    /// </summary>
    /// <param name="text">The text of the section.</param>
    /// <returns>The address; empty when it is no complete address of a web page.</returns>
    private static string Address(string text)
    {
        var address = OneLine(text);
        if (MarkdownLinkPattern().Match(address) is { Success: true } link)
            address = link.Groups["url"].Value;

        if (address.StartsWith('<') && address.EndsWith('>'))
            address = address[1..^1].Trim();

        return Uri.TryCreate(address, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) ? address : string.Empty;
    }

    /// <summary>
    /// Takes off the quotation marks and the marks of bold or code around a short answer.
    /// </summary>
    /// <remarks>
    /// Only marks around all of the text: the perspective Eltern von Kindern mit „Förderbedarf“ keeps the marks of its
    /// last word, since its first character is a letter.
    /// </remarks>
    /// <param name="text">The text.</param>
    private static string Unenclosed(string text)
    {
        var result = text.Trim();
        while (result.Length >= 2 && ENCLOSING_CHARACTERS.Contains(result[0]) && ENCLOSING_CHARACTERS.Contains(result[^1]))
            result = result[1..^1].Trim();

        return result;
    }

    /// <summary>
    /// Takes off the marks around a short answer and the period or exclamation mark at its end, also when the model put
    /// the period behind the quotation marks.
    /// </summary>
    /// <param name="text">The text.</param>
    private static string Bare(string text)
    {
        var result = text.Trim();
        string previous;
        do
        {
            previous = result;
            result = Unenclosed(result).TrimEnd('.', '!').Trim();
        }
        while (!string.Equals(result, previous, StringComparison.Ordinal));

        return result;
    }

    /// <summary>
    /// Gets a text in one line, with each run of spaces and line breaks as a single space.
    /// </summary>
    /// <param name="text">The text.</param>
    private static string OneLine(string text) => WhitespacePattern().Replace(text, " ").Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();

    [GeneratedRegex(@"^\[[^\]]*\]\((?<url>[^)\s]+)\)$")]
    private static partial Regex MarkdownLinkPattern();
}