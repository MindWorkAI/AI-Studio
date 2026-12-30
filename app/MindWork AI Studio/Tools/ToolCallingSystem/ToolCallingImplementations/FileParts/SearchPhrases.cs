using System.Text;
using System.Text.Json;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

/// <summary>
/// The phrases which a model asks a tool to find in a file, see FilePhraseSearcher.
/// </summary>
internal static class SearchPhrases
{
    /// <summary>
    /// How many phrases a call searches for at most.
    /// </summary>
    internal const int MAX_PHRASES = 5;

    /// <summary>
    /// How long a phrase may be, in UTF-16 code units. A search finds words or a short passage, not a page. The runtime
    /// holds the same limit, see MAX_PHRASE_CHARACTERS in runtime/src/file_data/phrases.rs.
    /// </summary>
    internal const int MAX_PHRASE_CHARACTERS = 200;

    /// <summary>
    /// Reads the phrases the model asked for.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <returns>The phrases, trimmed, as the model passed them.</returns>
    /// <exception cref="ArgumentException">The argument is missing or invalid, or one of the phrases holds nothing to search for.</exception>
    public static IReadOnlyList<string> Read(JsonElement arguments)
    {
        var phrases = ToolArgumentReader.ReadRequiredLines(arguments, FilePartArguments.PHRASES_ARGUMENT, MAX_PHRASES, MAX_PHRASE_CHARACTERS);
        var unsearchable = phrases.FirstOrDefault(phrase => !IsSearchable(phrase));
        return unsearchable is null
            ? phrases
            : throw new ArgumentException($"The phrase '{unsearchable}' of argument '{FilePartArguments.PHRASES_ARGUMENT}' holds no character which the tool can search for.");
    }

    /// <summary>
    /// Whether a phrase holds anything to search for: a character which is neither whitespace nor one which a search passes
    /// over, such as a soft hyphen. A phrase without one would match everywhere without matching anything.
    /// </summary>
    /// <remarks>
    /// The runtime refuses such a phrase as well, see is_searchable in runtime/src/file_data/phrases.rs. The tool checks it
    /// first, so that it can name the phrase and refuse the call before the user confirms it.
    /// </remarks>
    /// <param name="phrase">The phrase as the model passed it.</param>
    private static bool IsSearchable(string phrase) => phrase.EnumerateRunes().Any(character => !Rune.IsWhiteSpace(character) && !IsPassedOverInSearch(character));

    /// <summary>
    /// Whether a search passes over a character, as a reader does who never sees it, see is_ignored_in_search in
    /// runtime/src/prompt_injection/normalize.rs: the zero-width characters, the controls of the text direction, the soft
    /// hyphen, the combining grapheme joiner, the Arabic letter mark, the Mongolian vowel separator, the variation
    /// selectors, and the tag characters.
    /// </summary>
    private static bool IsPassedOverInSearch(Rune character) => character.Value is >= 0x200B and <= 0x200F or >= 0x2060 and <= 0x2064 or >= 0x2066 and <= 0x2069 or 0xFEFF or 0x00AD or 0x034F or 0x061C or 0x180E or >= 0xFE00 and <= 0xFE0F or >= 0xE0000 and <= 0xE007F;
}