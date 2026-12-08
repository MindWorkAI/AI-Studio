namespace AIStudio.AIOperations;

/// <summary>
/// Reads the names of members of enumerations, as models write them in their answers.
/// </summary>
/// <remarks>
/// The answer types of the AI operations keep such names as text, see AIOperationsJson.OPTIONS, so that a check can
/// say which word the model got wrong instead of failing on the first unknown one.
/// </remarks>
internal static class ModelAnswerNames
{
    /// <summary>
    /// The most characters of an ID or a name which an issue quotes, see Quote.
    /// </summary>
    private const int MAX_QUOTED_LENGTH = 40;

    /// <summary>
    /// Quotes a word of an answer in an issue, which goes into the log: an ID or a name, e.g., "C3", "meeting.date", or
    /// "IN_SLOT", as it is, and any other text as "…".
    /// </summary>
    /// <remarks>
    /// A model may write anything where an ID belongs, also a part of the content it was to place, and the log of AI
    /// Studio keeps no content. An ID or a name starts with an ASCII letter and holds ASCII letters, digits, dots,
    /// underscores, and hyphens only, so a sentence or a value, e.g., a name with a space or a date, never shows.
    /// </remarks>
    /// <param name="text">The word, as the model wrote it; null when it wrote none.</param>
    public static string Quote(string? text)
    {
        var word = text?.Trim() ?? string.Empty;
        if (word.Length is 0 or > MAX_QUOTED_LENGTH || !char.IsAsciiLetter(word[0]))
            return "…";

        foreach (var character in word)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character is not '.' and not '_' and not '-')
                return "…";
        }

        return word;
    }

    /// <summary>
    /// Reads the name of a member of an enumeration: in any case, with spaces or hyphens for underscores.
    /// </summary>
    /// <typeparam name="T">The enumeration.</typeparam>
    /// <param name="text">The name, as the model wrote it; null when it wrote none.</param>
    /// <param name="value">The member; its default when the text names none.</param>
    /// <returns>Whether the text names a member.</returns>
    public static bool TryRead<T>(string? text, out T value) where T : struct, Enum
    {
        value = default;
        var name = text?.Trim().Replace(' ', '_').Replace('-', '_');
        var match = Enum.GetNames<T>().FirstOrDefault(candidate => string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase));
        if (match is null)
            return false;

        value = Enum.Parse<T>(match);
        return true;
    }
}