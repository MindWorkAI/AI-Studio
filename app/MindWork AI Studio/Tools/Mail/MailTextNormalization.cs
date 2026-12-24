using System.Text;
using System.Text.RegularExpressions;

namespace AIStudio.Tools.Mail;

/// <summary>
/// Cleans up the text of a mail, its header fields included, before anybody reads it.
/// </summary>
/// <remarks>
/// Characters nobody sees go first. They are the ones the prompt injection filter of the runtime
/// treats as invisible (normalize::is_invisible), plus the soft hyphen and the combining grapheme
/// joiner. Newsletters pad their preview text with long runs of them, which would leave lines behind
/// that look empty. Removing them costs the filter nothing, as it reads past them anyway:
/// "ig&lt;zero-width space&gt;nore" is "ignore" to it. The two extra characters are ones the filter
/// does not read past, so without them a hidden word gets whole again for it. Only the tag characters
/// are left to the filter: it removes them as well, but first reads what they spell.<br/><br/>
/// A single joiner stays where it holds an emoji together or connects two letters, as in Persian and
/// Hindi. The filter decides more precisely which joiners a text needs (normalize::is_needed_in_text)
/// and removes the others afterward.
/// </remarks>
public static partial class MailTextNormalization
{
    private const char NO_BREAK_SPACE = (char)0x00A0;

    /// <summary>
    /// Cleans up the body: unified line breaks, no trailing whitespace, at most one empty line in a row.
    /// </summary>
    /// <remarks>
    /// A line which starts with a no-break space loses its whole indentation. That is padding, and
    /// four spaces of it would make the line a code block in Markdown. Other indentation stays, as
    /// it is what nests the lists of the converted HTML.
    /// </remarks>
    /// <param name="text">The body as it was converted.</param>
    /// <returns>The cleaned-up body.</returns>
    public static string NormalizeBody(string text)
    {
        var lines = WithoutInvisibleCharacters(text)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n')
            .Select(line => line.Length > 0 && line[0] == NO_BREAK_SPACE ? line.TrimStart(NO_BREAK_SPACE, ' ') : line)
            .Select(line => line.Replace(NO_BREAK_SPACE, ' ').TrimEnd());

        var body = new StringBuilder();
        var emptyLines = 0;
        foreach (var line in lines)
        {
            if (line.Length is 0)
            {
                emptyLines++;
                continue;
            }

            if (body.Length > 0)
                body.Append('\n', emptyLines > 0 ? 2 : 1);

            body.Append(line);
            emptyLines = 0;
        }

        return body.ToString();
    }

    /// <summary>
    /// Cleans up a header field, e.g. a subject, a display name, or a file name, into one line.
    /// </summary>
    /// <remarks>
    /// An encoded header may decode to line breaks. Kept, they would let a subject start lines of
    /// its own, e.g. a forged "From:" line in the header block AI Studio writes above the text.
    /// </remarks>
    /// <param name="value">The decoded value.</param>
    /// <returns>The value on one line, with every run of whitespace and control characters as one space.</returns>
    public static string NormalizeHeaderValue(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var cleaned = WithoutInvisibleCharacters(value).Select(character => char.IsControl(character) || character == NO_BREAK_SPACE ? ' ' : character);
        return string.Join(' ', string.Concat(cleaned).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private static string WithoutInvisibleCharacters(string text) => InvisibleCharacter().Replace(text, "${joiner}");

    /// <summary>
    /// Matches a character nobody sees. The group "joiner" holds a joiner which stays: one between two
    /// emojis, or one next to letters which it shapes, i.e., those of the Arabic and Indic scripts.
    /// </summary>
    /// <remarks>
    /// Most emojis take up two characters in .NET (category Cs), the others are symbols. The arrow
    /// U+2194, which belongs to the emoji of a shaken head, is the only one of another category.
    /// </remarks>
    [GeneratedRegex(@"(?<joiner>(?<=[\p{Cs}\p{So}\uFE0F])\u200D(?=[\p{Cs}\p{So}\u2194])|(?<=[\u0600-\u0DFF\u1000-\u109F\u1780-\u18AF])(?:\u200D(?![\u00AD\u034F\uFEFF\u200B-\u200F\u2060-\u2064\u2066-\u2069])|\u200C(?=[\u0600-\u0DFF\u1000-\u109F\u1780-\u18AF])))|[\u00AD\u034F\uFEFF\u200B-\u200F\u2060-\u2064\u2066-\u2069]")]
    private static partial Regex InvisibleCharacter();
}