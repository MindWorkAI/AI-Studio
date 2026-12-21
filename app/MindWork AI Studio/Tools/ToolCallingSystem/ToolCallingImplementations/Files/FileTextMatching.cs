using System.Globalization;
using System.Text;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// Finds phrases in the text of a file as a person reading it would: regardless of case, of how a character is composed,
/// and of how many spaces or line breaks stand between two words.
/// </summary>
/// <remarks>
/// The comparison is that of the invariant culture, ignoring case. So "Kündigung" finds "KÜNDIGUNG", an ä written as one
/// character finds one written as an a with two dots (NFC and NFD, as files from macOS hold them), and a soft hyphen inside
/// a word does not hide it, while an ä never finds an a. Every run of whitespace in the text and in a phrase counts as one
/// space, so a phrase finds its words across a line break inside a page. A phrase is found only within the text it is
/// searched in, so never across the edge of a line, a page, or a row, which each come as a text of their own.
/// </remarks>
internal static class FileTextMatching
{
    private static readonly CompareInfo COMPARISON = CultureInfo.InvariantCulture.CompareInfo;

    private const CompareOptions OPTIONS = CompareOptions.IgnoreCase;

    /// <summary>
    /// Writes a phrase as it is compared: trimmed, with one space for every run of whitespace.
    /// </summary>
    /// <param name="phrase">The phrase as the model passed it.</param>
    public static string NormalizePhrase(string phrase) => Collapse(phrase.Trim(), null);

    /// <summary>
    /// Whether a phrase holds anything to search for. A phrase of characters which the comparison ignores, such as a soft
    /// hyphen, would match everywhere without matching anything.
    /// </summary>
    /// <param name="normalizedPhrase">The phrase, see NormalizePhrase.</param>
    public static bool IsSearchable(string normalizedPhrase) => normalizedPhrase.Length > 0 && COMPARISON.IndexOf(normalizedPhrase.AsSpan(), normalizedPhrase.AsSpan(), OPTIONS, out var length) == 0 && length > 0;

    /// <summary>
    /// Finds the phrases in a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="normalizedPhrases">The phrases, see NormalizePhrase, each searchable.</param>
    /// <returns>The matches in the order of their start in the text. Matches of one phrase never overlap; those of different phrases may.</returns>
    public static IReadOnlyList<FileTextMatch> Find(string text, IReadOnlyList<string> normalizedPhrases)
    {
        var map = new List<int>(text.Length);
        var collapsed = Collapse(text, map);
        var matches = new List<FileTextMatch>();
        for (var phraseIndex = 0; phraseIndex < normalizedPhrases.Count; phraseIndex++)
        {
            var phrase = normalizedPhrases[phraseIndex];
            var start = 0;
            while (start < collapsed.Length)
            {
                var index = COMPARISON.IndexOf(collapsed.AsSpan(start), phrase.AsSpan(), OPTIONS, out var length);
                if (index < 0 || length == 0)
                    break;

                var first = start + index;
                var end = first + length;
                matches.Add(new FileTextMatch(map[first], map[end - 1] + 1, phraseIndex));
                start = end;
            }
        }

        return [..matches.OrderBy(match => match.Start).ThenBy(match => match.End)];
    }

    /// <summary>
    /// Writes a text with one space for every run of whitespace.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="map">Receives, for each character written, where it stands in the text, or null when nobody needs to know.</param>
    private static string Collapse(string text, List<int>? map)
    {
        var collapsed = new StringBuilder(text.Length);
        var inWhitespace = false;
        for (var index = 0; index < text.Length; index++)
        {
            if (char.IsWhiteSpace(text[index]))
            {
                if (inWhitespace)
                    continue;

                inWhitespace = true;
                collapsed.Append(' ');
            }
            else
            {
                inWhitespace = false;
                collapsed.Append(text[index]);
            }

            map?.Add(index);
        }

        return collapsed.ToString();
    }
}