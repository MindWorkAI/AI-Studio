using System.Globalization;

namespace AIStudio.Tools.Word;

/// <summary>
/// Writes the dates which an export puts into a Word template.
/// </summary>
internal static class WordDates
{
    /// <summary>
    /// The pattern of the weekday in a date pattern of .NET.
    /// </summary>
    private const string WEEKDAY = "dddd";

    /// <summary>
    /// The characters which separate the weekday from the rest of a date, e.g., the comma of "Monday, November 30, 2026".
    /// </summary>
    private static readonly char[] SEPARATORS = [' ', ',', '\u060C', '\u3001'];

    /// <summary>
    /// Writes a date in full, the way letters and reports of a language state it, without the weekday, e.g.,
    /// "30. November 2026" in German or "November 30, 2026" in US English.
    /// </summary>
    /// <param name="date">The date.</param>
    /// <param name="culture">The culture of the language of the document.</param>
    /// <returns>The date.</returns>
    public static string LongDateOf(DateOnly date, CultureInfo culture) => date.ToString(WithoutWeekday(culture.DateTimeFormat.LongDatePattern), culture);

    /// <summary>
    /// Removes the weekday from a date pattern, together with what separates it from the rest of the date.
    /// </summary>
    /// <remarks>
    /// The long date pattern of most cultures starts or ends with the weekday, e.g., "dddd, d. MMMM yyyy" in German.
    /// Text in quotes, such as "'de'" in Spanish, stays as it is.
    /// </remarks>
    /// <param name="pattern">The pattern.</param>
    /// <returns>The pattern without the weekday; the pattern itself when it holds none.</returns>
    internal static string WithoutWeekday(string pattern)
    {
        var index = WeekdayIndexOf(pattern);
        if (index < 0)
            return pattern;

        var before = pattern[..index].TrimEnd(SEPARATORS);
        var after = pattern[(index + WEEKDAY.Length)..].TrimStart(SEPARATORS);
        if (before.Length is 0)
            return after;

        return after.Length is 0 ? before : $"{before} {after}";
    }

    /// <summary>
    /// Finds the weekday in a date pattern, outside of quoted text.
    /// </summary>
    /// <returns>The index of the weekday; -1 when the pattern holds none.</returns>
    private static int WeekdayIndexOf(string pattern)
    {
        var quote = '\0';
        for (var index = 0; index < pattern.Length; index++)
        {
            var character = pattern[index];
            if (quote is not '\0')
            {
                if (character == quote)
                    quote = '\0';

                continue;
            }

            if (character is '\'' or '"')
            {
                quote = character;
                continue;
            }

            if (character is '\\')
            {
                index++;
                continue;
            }

            if (string.CompareOrdinal(pattern, index, WEEKDAY, 0, WEEKDAY.Length) == 0 && (index + WEEKDAY.Length >= pattern.Length || pattern[index + WEEKDAY.Length] is not 'd'))
                return index;

            // A run of d longer than the weekday is no weekday; skip it whole:
            if (character is 'd')
                while (index + 1 < pattern.Length && pattern[index + 1] is 'd')
                    index++;
        }

        return -1;
    }
}