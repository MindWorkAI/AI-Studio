using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;

using AIStudio.Chat;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Reads the arguments a model passes to a tool, and refuses wrong ones.
/// </summary>
/// <remarks>
/// A wrong argument is refused rather than guessed at: a placeholder such as 0 is not a page, and
/// quietly reading it as "no page" would do something the model did not ask for. The model reads
/// the refusal and tries again, so every refusal says what arrived, what would have been right,
/// and, for an optional argument, that leaving it out is always an option. A model which believes
/// the argument has to be there otherwise keeps trying placeholders, and every attempt costs one of
/// the tool calls an answer may make.<br/><br/>
/// A null counts the same as leaving an argument out: with a strict schema, a model has to pass
/// every argument and passes null for one it does not want to set.
/// </remarks>
internal static class ToolArgumentReader
{
    /// <summary>
    /// How much of a wrongly passed argument a refusal repeats back to the model.
    /// </summary>
    /// <remarks>
    /// Enough for a GUID in quotes. The model sent the value itself, so repeating all of it back
    /// only costs tokens.
    /// </remarks>
    private const int MAX_ARGUMENT_ECHO_LENGTH = 40;

    /// <summary>
    /// The first year of a date without a time, see ReadOptionalDates.
    /// </summary>
    private const int FIRST_YEAR = 1900;

    /// <summary>
    /// The last year of a date without a time, see ReadOptionalDates.
    /// </summary>
    private const int LAST_YEAR = 2999;

    private const string DATE_FORMAT = "yyyy-MM-dd";

    private const string DATE_EXPECTATION = "a date such as 2027-01-31";

    private static readonly string[] DATE_TIME_FORMATS_WITH_OFFSET = ["yyyy-MM-dd'T'HH:mmzzz", "yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz"];

    private static readonly string[] DATE_TIME_FORMATS_IN_UTC = ["yyyy-MM-dd'T'HH:mm'Z'", "yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'"];

    private static readonly string[] DATE_TIME_FORMATS_WITHOUT_OFFSET = ["yyyy-MM-dd", "yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"];

    /// <summary>
    /// Reads a string argument the model always has to pass.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <returns>The value, trimmed and never empty.</returns>
    /// <exception cref="ArgumentException">The argument is missing, no string, or empty.</exception>
    public static string ReadRequiredString(JsonElement arguments, string propertyName)
    {
        if (!TryGetArgument(arguments, propertyName, out var value))
            throw new ArgumentException($"Missing required argument '{propertyName}'.");

        var text = ReadString(propertyName, value, whenLeftOut: null);
        if (string.IsNullOrWhiteSpace(text))
            throw InvalidArgument(propertyName, value, "a non-empty string", whenLeftOut: null);

        return text;
    }

    /// <summary>
    /// Reads a text the model always has to pass and which counts exactly as it is, such as the content of a file.
    /// </summary>
    /// <remarks>
    /// Unlike the other readers, this one keeps the white space at both ends and takes an empty text: a file may begin
    /// with an indentation, ends with a line break, and may be empty.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <returns>The text, exactly as the model passed it.</returns>
    /// <exception cref="ArgumentException">The argument is missing, no string, or holds the character NUL, which no text contains.</exception>
    public static string ReadRequiredText(JsonElement arguments, string propertyName)
    {
        if (!TryGetArgument(arguments, propertyName, out var value))
            throw new ArgumentException($"Missing required argument '{propertyName}'.");

        var text = ReadUntrimmedString(propertyName, value, whenLeftOut: null);
        if (text.Contains('\0'))
            throw Refusal($"Argument '{propertyName}' must be a text, but holds the character NUL (U+0000).", whenLeftOut: null);

        return text;
    }

    /// <summary>
    /// Reads a string argument the model always has to pass, and which has to be a single line of limited length.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="maxCharacters">How long the line may be.</param>
    /// <returns>The line, trimmed and never empty.</returns>
    /// <exception cref="ArgumentException">The argument is missing, no string, empty, too long, or holds a line break or another control character.</exception>
    public static string ReadRequiredLine(JsonElement arguments, string propertyName, int maxCharacters)
    {
        var text = ReadRequiredString(arguments, propertyName);
        CheckLine(propertyName, text, maxCharacters, whenLeftOut: null);
        return text;
    }

    /// <summary>
    /// Reads an argument the model always has to pass, and which has to be a positive integer.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentException">The argument is missing or no positive integer.</exception>
    public static int ReadRequiredPositiveInt(JsonElement arguments, string propertyName) => TryGetArgument(arguments, propertyName, out var value)
        ? ReadPositiveInt(propertyName, value, whenLeftOut: null)
        : throw new ArgumentException($"Missing required argument '{propertyName}'.");

    /// <summary>
    /// Reads an optional string argument.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="whenLeftOut">What happens without the argument, completing "Leave it out ...".</param>
    /// <returns>The value, trimmed, or null when the model left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is no string.</exception>
    public static string? ReadOptionalString(JsonElement arguments, string propertyName, string whenLeftOut)
    {
        if (!TryGetArgument(arguments, propertyName, out var value))
            return null;

        return ReadString(propertyName, value, whenLeftOut);
    }

    /// <summary>
    /// Reads an optional string argument which has to be a single line of limited length.
    /// </summary>
    /// <remarks>
    /// For what ends up in a search, such as a part of an address. An empty string is refused
    /// rather than read as leaving the argument out: it asks for nothing, and in a search it would
    /// match everything.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="maxCharacters">How long the line may be.</param>
    /// <param name="whenLeftOut">What happens without the argument, completing "Leave it out ...".</param>
    /// <returns>The line, trimmed and never empty, or null when the model left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is no string, empty, too long, or holds a line break or another control character.</exception>
    public static string? ReadOptionalLine(JsonElement arguments, string propertyName, int maxCharacters, string whenLeftOut)
    {
        var text = ReadOptionalString(arguments, propertyName, whenLeftOut);
        if (text is null)
            return null;

        if (text.Length == 0)
            throw Refusal($"Argument '{propertyName}' must not be empty.", whenLeftOut);

        CheckLine(propertyName, text, maxCharacters, whenLeftOut);
        return text;
    }

    /// <summary>
    /// Reads an optional argument which has to be a positive integer.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="whenLeftOut">What happens without the argument, completing "Leave it out ...".</param>
    /// <returns>The value, or null when the model left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is no positive integer.</exception>
    public static int? ReadOptionalPositiveInt(JsonElement arguments, string propertyName, string whenLeftOut) => TryGetArgument(arguments, propertyName, out var value)
        ? ReadPositiveInt(propertyName, value, whenLeftOut)
        : null;

    /// <summary>
    /// Reads an argument the model always has to pass, and which has to be a whole number within a range, such as how many payments a year has.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="minimum">The smallest number allowed.</param>
    /// <param name="maximum">The largest number allowed.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentException">The argument is missing, no whole number, or outside of the range.</exception>
    public static int ReadRequiredInt(JsonElement arguments, string propertyName, int minimum, int maximum) => TryGetArgument(arguments, propertyName, out var value)
        ? ReadInt(propertyName, value, minimum, maximum, whenLeftOut: null)
        : throw new ArgumentException($"Missing required argument '{propertyName}'.");

    /// <summary>
    /// Reads an optional argument which has to be a whole number within a range, such as an exponent, which may be negative.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="minimum">The smallest number allowed.</param>
    /// <param name="maximum">The largest number allowed.</param>
    /// <param name="whenLeftOut">What happens without the argument, completing "Leave it out ...".</param>
    /// <returns>The value, or null when the model left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is no whole number, or outside of the range.</exception>
    public static int? ReadOptionalInt(JsonElement arguments, string propertyName, int minimum, int maximum, string whenLeftOut) => TryGetArgument(arguments, propertyName, out var value)
        ? ReadInt(propertyName, value, minimum, maximum, whenLeftOut)
        : null;

    private static int ReadInt(string propertyName, JsonElement value, int minimum, int maximum, string? whenLeftOut) => value.ValueKind is JsonValueKind.Number && value.TryGetInt32(out var number) && number >= minimum && number <= maximum
        ? number
        : throw InvalidArgument(propertyName, value, string.Create(CultureInfo.InvariantCulture, $"a whole number from {minimum:N0} to {maximum:N0}"), whenLeftOut);

    /// <summary>
    /// Reads an optional argument which has to be true or false.
    /// </summary>
    /// <remarks>
    /// Only a JSON boolean counts. A string such as "true" is refused, since a model which writes
    /// one may just as well write "yes", and guessing what it meant is what this reader avoids.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="whenLeftOut">What happens without the argument, completing "Leave it out ...".</param>
    /// <returns>The value, or null when the model left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is no boolean.</exception>
    public static bool? ReadOptionalBoolean(JsonElement arguments, string propertyName, string whenLeftOut) =>
        TryGetArgument(arguments, propertyName, out var value) ? ReadBoolean(propertyName, value, whenLeftOut) : null;

    /// <summary>
    /// Reads an argument the model always has to pass, and which has to be true or false, see ReadOptionalBoolean.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentException">The argument is missing or no boolean.</exception>
    public static bool ReadRequiredBoolean(JsonElement arguments, string propertyName) => TryGetArgument(arguments, propertyName, out var value)
        ? ReadBoolean(propertyName, value, whenLeftOut: null)
        : throw new ArgumentException($"Missing required argument '{propertyName}'.");

    private static bool ReadBoolean(string propertyName, JsonElement value, string? whenLeftOut) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw InvalidArgument(propertyName, value, "true or false", whenLeftOut),
    };

    /// <summary>
    /// Reads an optional argument which has to be a date, or a date with a time of day.
    /// </summary>
    /// <remarks>
    /// The model writes the dates the user speaks of, and the user speaks of their own time zone.
    /// So a date stands for its beginning there, and a time of day without an offset is a time
    /// there as well. Only a time with an offset or a Z keeps the offset it states. Everything else,
    /// such as "yesterday" or a date in another order, is refused.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="timeZone">The time zone of the user.</param>
    /// <param name="whenLeftOut">What happens without the argument, completing "Leave it out ...".</param>
    /// <returns>The point in time, or null when the model left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is no date in one of the accepted forms.</exception>
    public static DateTimeOffset? ReadOptionalDateTime(JsonElement arguments, string propertyName, TimeZoneInfo timeZone, string whenLeftOut)
    {
        if (!TryGetArgument(arguments, propertyName, out var value))
            return null;

        if (!TryGetText(value, out var text) || !TryParseDateTime(text.Trim(), timeZone, out var pointInTime))
            throw InvalidArgument(propertyName, value, "a date such as 2026-09-01, or a date with a time of day such as 2026-09-01T14:30", whenLeftOut);

        return pointInTime;
    }

    private static bool TryParseDateTime(string text, TimeZoneInfo timeZone, out DateTimeOffset pointInTime)
    {
        if (DateTimeOffset.TryParseExact(text, DATE_TIME_FORMATS_WITH_OFFSET, CultureInfo.InvariantCulture, DateTimeStyles.None, out pointInTime))
            return true;

        // Without AssumeUniversal, a Z would get the offset of this computer:
        if (DateTimeOffset.TryParseExact(text, DATE_TIME_FORMATS_IN_UTC, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out pointInTime))
            return true;

        if (DateTime.TryParseExact(text, DATE_TIME_FORMATS_WITHOUT_OFFSET, CultureInfo.InvariantCulture, DateTimeStyles.None, out var localTime))
        {
            pointInTime = new DateTimeOffset(localTime, timeZone.GetUtcOffset(localTime));
            return true;
        }

        pointInTime = default;
        return false;
    }

    /// <summary>
    /// Reads an optional argument which has to be one of the values the tool offers.
    /// </summary>
    /// <remarks>
    /// The values are compared exactly, because the schema offers them exactly so.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="allowedValues">The values the tool offers.</param>
    /// <param name="whenLeftOut">What happens without the argument, completing "Leave it out ...".</param>
    /// <returns>The value, or null when the model left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is none of the offered values.</exception>
    public static string? ReadOptionalChoice(JsonElement arguments, string propertyName, IReadOnlyCollection<string> allowedValues, string whenLeftOut)
    {
        if (!TryGetArgument(arguments, propertyName, out var value))
            return null;

        if (!TryReadChoice(value, allowedValues, out var choice))
            throw InvalidArgument(propertyName, value, $"one of {string.Join(", ", allowedValues)}", whenLeftOut);

        return choice;
    }

    /// <summary>
    /// Reads an argument the model always has to pass as one of the values the tool offers.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="allowedValues">The values the tool offers.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentException">The argument is missing or none of the offered values.</exception>
    public static string ReadRequiredChoice(JsonElement arguments, string propertyName, IReadOnlyCollection<string> allowedValues)
    {
        if (!TryGetArgument(arguments, propertyName, out var value))
            throw new ArgumentException($"Missing required argument '{propertyName}'. It must be one of {string.Join(", ", allowedValues)}.");

        if (!TryReadChoice(value, allowedValues, out var choice))
            throw InvalidArgument(propertyName, value, $"one of {string.Join(", ", allowedValues)}", whenLeftOut: null);

        return choice;
    }

    /// <summary>
    /// Reads an optional argument which has to be a list of values the tool offers.
    /// </summary>
    /// <remarks>
    /// The values are compared exactly, because the schema offers them exactly so. An empty list is
    /// refused rather than read as leaving the argument out: it asks for none of the values, and
    /// what leaving it out does instead is for the refusal to say. A value the model names twice
    /// counts once.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="allowedValues">The values the tool offers.</param>
    /// <param name="whenLeftOut">What happens without the argument, completing "Leave it out ...".</param>
    /// <returns>The values in the order the model named them, or null when it left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is no list, an empty one, or holds a value the tool does not offer.</exception>
    public static IReadOnlyList<string>? ReadOptionalChoices(JsonElement arguments, string propertyName, IReadOnlyCollection<string> allowedValues, string whenLeftOut)
    {
        if (!TryGetArgument(arguments, propertyName, out var value))
            return null;

        var offeredValues = string.Join(", ", allowedValues);
        if (value.ValueKind is not JsonValueKind.Array || value.GetArrayLength() == 0)
            throw InvalidArgument(propertyName, value, $"a list of one or more of {offeredValues}", whenLeftOut);

        var choices = new List<string>(value.GetArrayLength());
        foreach (var item in value.EnumerateArray())
        {
            if (!TryReadChoice(item, allowedValues, out var choice))
                throw InvalidListValue(propertyName, item, $"one of {offeredValues}", whenLeftOut);

            if (!choices.Contains(choice, StringComparer.Ordinal))
                choices.Add(choice);
        }

        return choices;
    }

    /// <summary>
    /// Reads a list of single lines of limited length which the model always has to pass, such as the phrases of a search.
    /// </summary>
    /// <remarks>
    /// An empty line is refused rather than left out of the list: in a search, it would match everything. A line which
    /// the model passes twice counts once.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="maxCount">How many lines the list may hold.</param>
    /// <param name="maxCharacters">How long each line may be.</param>
    /// <returns>The lines, trimmed, never empty, and in the order the model named them.</returns>
    /// <exception cref="ArgumentException">The argument is missing, no list, an empty or too long one, or holds a value which is no string, empty, too long, or holds a line break or another control character.</exception>
    public static IReadOnlyList<string> ReadRequiredLines(JsonElement arguments, string propertyName, int maxCount, int maxCharacters)
    {
        if (!TryGetArgument(arguments, propertyName, out var value))
            throw new ArgumentException($"Missing required argument '{propertyName}'.");

        if (value.ValueKind is not JsonValueKind.Array || value.GetArrayLength() == 0)
            throw InvalidArgument(propertyName, value, $"a list of 1 to {maxCount} strings", whenLeftOut: null);

        if (value.GetArrayLength() > maxCount)
            throw Refusal($"Argument '{propertyName}' must hold at most {maxCount} values, but held {value.GetArrayLength()}.", whenLeftOut: null);

        var lines = new List<string>(value.GetArrayLength());
        foreach (var item in value.EnumerateArray())
        {
            var line = TryGetText(item, out var text) ? text.Trim() : null;
            if (string.IsNullOrEmpty(line))
                throw InvalidListValue(propertyName, item, "a non-empty string", whenLeftOut: null);

            if (line.Length > maxCharacters)
                throw Refusal($"Every value of argument '{propertyName}' must be at most {maxCharacters} characters long, but one had {line.Length}.", whenLeftOut: null);

            if (line.Any(char.IsControl))
                throw Refusal($"Every value of argument '{propertyName}' must be a single line, without control characters such as line breaks.", whenLeftOut: null);

            if (!lines.Contains(line, StringComparer.Ordinal))
                lines.Add(line);
        }

        return lines;
    }

    /// <summary>
    /// Reads a list of objects which the model always has to pass, such as the columns of a table.
    /// </summary>
    /// <remarks>
    /// Only the tool knows what the objects hold, so it reads and checks their properties itself.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="expectation">What the objects hold, completing "must be ...", such as "an object with the string 'name'".</param>
    /// <returns>The objects in the order the model named them; the list may be empty.</returns>
    /// <exception cref="ArgumentException">The argument is missing, no list, or holds anything but objects.</exception>
    public static IReadOnlyList<JsonElement> ReadRequiredObjects(JsonElement arguments, string propertyName, string expectation) => ReadRequiredItems(arguments, propertyName, JsonValueKind.Object, "a list of objects", expectation);

    /// <summary>
    /// Reads a list of objects which the model may leave out, such as the values which the formulas of a table use.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="expectation">What the objects hold, completing "must be ...", see ReadRequiredObjects.</param>
    /// <param name="whenLeftOut">What leaving the argument out does, completing "Leave it out ...".</param>
    /// <returns>The objects in the order the model named them; none when the argument was left out.</returns>
    /// <exception cref="ArgumentException">The argument is no list, or holds anything but objects.</exception>
    public static IReadOnlyList<JsonElement> ReadOptionalObjects(JsonElement arguments, string propertyName, string expectation, string whenLeftOut) =>
        TryGetArgument(arguments, propertyName, out var value) ? ReadItems(value, propertyName, JsonValueKind.Object, "a list of objects", expectation, whenLeftOut) : [];

    /// <summary>
    /// Reads an optional list whose values only the tool can judge, such as numbers which may stand in quotes or not.
    /// </summary>
    /// <remarks>
    /// Every value stays where it stands, also one which is there twice.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="whenLeftOut">What happens without the argument, completing "Leave it out ...".</param>
    /// <param name="expectation">What the argument has to be, completing "must be ...".</param>
    /// <returns>The values in the order the model named them, which may be none, or null when it left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is no list.</exception>
    public static IReadOnlyList<JsonElement>? ReadOptionalValues(JsonElement arguments, string propertyName, string whenLeftOut, string expectation = "a list")
    {
        if (!TryGetArgument(arguments, propertyName, out var value))
            return null;

        return value.ValueKind is JsonValueKind.Array ? [..value.EnumerateArray()] : throw InvalidArgument(propertyName, value, expectation, whenLeftOut);
    }

    /// <summary>
    /// Reads a list which the model always has to pass, and whose values only the tool can judge.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="expectation">What the argument has to be, completing "must be ...".</param>
    /// <returns>The values in the order the model named them, which may be none.</returns>
    /// <exception cref="ArgumentException">The argument is missing or no list.</exception>
    public static IReadOnlyList<JsonElement> ReadRequiredValues(JsonElement arguments, string propertyName, string expectation)
    {
        if (!TryGetArgument(arguments, propertyName, out var value))
            throw new ArgumentException($"Missing required argument '{propertyName}'. It must be {expectation}.");

        return value.ValueKind is JsonValueKind.Array ? [..value.EnumerateArray()] : throw InvalidArgument(propertyName, value, expectation, whenLeftOut: null);
    }

    /// <summary>
    /// Reads an optional list of days of the calendar, such as the dates of payments.
    /// </summary>
    /// <remarks>
    /// Unlike the points in time of ReadOptionalDateTime, they belong to no time zone. Every date stays where it stands, also one
    /// which is there twice.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="whenLeftOut">What happens without the argument, completing "Leave it out ...".</param>
    /// <returns>The dates in the order the model named them, which may be none, or null when it left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is no list, or holds anything but dates in the accepted form and range.</exception>
    public static IReadOnlyList<DateOnly>? ReadOptionalDates(JsonElement arguments, string propertyName, string whenLeftOut) =>
        ReadOptionalValues(arguments, propertyName, whenLeftOut, "a list of dates such as [\"2027-01-31\", \"2027-02-28\"]") is { } values ? [..values.Select((value, index) => ReadDate(value, propertyName, index))] : null;

    /// <summary>
    /// Reads an optional day of the calendar, such as the date of the first payment, see ReadOptionalDates.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="whenLeftOut">What happens without the argument, completing "Leave it out ...".</param>
    /// <returns>The date, or null when the model left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is no date in the accepted form and range.</exception>
    public static DateOnly? ReadOptionalDate(JsonElement arguments, string propertyName, string whenLeftOut)
    {
        if (!TryGetArgument(arguments, propertyName, out var value))
            return null;

        if (!TryReadDate(value, out var date))
            throw InvalidArgument(propertyName, value, DATE_EXPECTATION, whenLeftOut);

        return IsInRange(date) ? date : throw InvalidArgument(propertyName, value, $"a date between {FIRST_YEAR} and {LAST_YEAR}", whenLeftOut);
    }

    private static DateOnly ReadDate(JsonElement value, string propertyName, int index)
    {
        if (!TryReadDate(value, out var date))
            throw new ArgumentException($"Every value of argument '{propertyName}' must be {DATE_EXPECTATION}, but value {index + 1} was {Echo(value)}.");

        return IsInRange(date) ? date : throw new ArgumentException($"Every date of argument '{propertyName}' must lie between {FIRST_YEAR} and {LAST_YEAR}, but value {index + 1} was {Echo(value)}.");
    }

    private static bool TryReadDate(JsonElement value, out DateOnly date)
    {
        date = default;
        return TryGetText(value, out var text) && DateOnly.TryParseExact(text.Trim(), DATE_FORMAT, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    /// <summary>
    /// A year with a digit too few or too many is a slip, and would still be computed with.
    /// </summary>
    private static bool IsInRange(DateOnly date) => date.Year is >= FIRST_YEAR and <= LAST_YEAR;

    /// <summary>
    /// Reads a list of lists which the model always has to pass, such as the rows of a table.
    /// </summary>
    /// <remarks>
    /// Only the tool knows what the inner lists hold, so it reads and checks their values itself.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="expectation">What the inner lists hold, completing "must be ...", such as "a list with one string for each column". It is best to end with an example of the whole argument, since models forget one of the two brackets.</param>
    /// <returns>The inner lists in the order the model named them; there may be none.</returns>
    /// <exception cref="ArgumentException">The argument is missing, no list, or holds anything but lists.</exception>
    public static IReadOnlyList<JsonElement> ReadRequiredLists(JsonElement arguments, string propertyName, string expectation) => ReadRequiredItems(arguments, propertyName, JsonValueKind.Array, DescribeLists(expectation), expectation);

    /// <summary>
    /// Reads a list of lists which the model may leave out, such as the rows of a matrix.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="expectation">What the inner lists hold, completing "must be ...", see ReadRequiredLists.</param>
    /// <param name="whenLeftOut">When to leave the argument out, or what that does, completing "Leave it out ...".</param>
    /// <returns>The inner lists in the order the model named them, which may be none, or null when it left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is no list, or holds anything but lists.</exception>
    public static IReadOnlyList<JsonElement>? ReadOptionalLists(JsonElement arguments, string propertyName, string expectation, string whenLeftOut) =>
        TryGetArgument(arguments, propertyName, out var value) ? ReadItems(value, propertyName, JsonValueKind.Array, DescribeLists(expectation), expectation, whenLeftOut) : null;

    private static string DescribeLists(string expectation) => $"a list of lists, each of them {expectation}";

    private static List<JsonElement> ReadRequiredItems(JsonElement arguments, string propertyName, JsonValueKind itemKind, string listExpectation, string itemExpectation) => TryGetArgument(arguments, propertyName, out var value)
        ? ReadItems(value, propertyName, itemKind, listExpectation, itemExpectation, whenLeftOut: null)
        : throw new ArgumentException($"Missing required argument '{propertyName}'.");

    private static List<JsonElement> ReadItems(JsonElement value, string propertyName, JsonValueKind itemKind, string listExpectation, string itemExpectation, string? whenLeftOut)
    {
        if (value.ValueKind is not JsonValueKind.Array)
            throw InvalidArgument(propertyName, value, listExpectation, whenLeftOut);

        var items = new List<JsonElement>(value.GetArrayLength());
        foreach (var item in value.EnumerateArray())
            items.Add(item.ValueKind == itemKind ? item : throw Refusal($"Every value of argument '{propertyName}' must be {itemExpectation}, but value {items.Count + 1} was {Echo(item)}.", whenLeftOut));

        return items;
    }

    /// <summary>
    /// Reads an optional list of names with their values, see NamedArgumentValue.EntrySchema.
    /// </summary>
    /// <remarks>
    /// An empty list says the same as leaving the argument out: there is nothing to name. A name which the model passes
    /// twice comes back twice, since only the tool knows whether that makes sense.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="whenLeftOut">What happens without the argument, completing "Leave it out ...".</param>
    /// <returns>The pairs in the order the model named them; none when it left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is no list, or holds anything but objects with a name and a text as its value.</exception>
    public static IReadOnlyList<NamedArgumentValue> ReadOptionalNamedValues(JsonElement arguments, string propertyName, string whenLeftOut)
    {
        const string EXPECTATION = $"an object with the strings '{NamedArgumentValue.NAME_PROPERTY}', which is not empty, and '{NamedArgumentValue.VALUE_PROPERTY}'";
        if (!TryGetArgument(arguments, propertyName, out var value))
            return [];

        if (value.ValueKind is not JsonValueKind.Array)
            throw InvalidArgument(propertyName, value, "a list of objects", whenLeftOut);

        var pairs = new List<NamedArgumentValue>(value.GetArrayLength());
        foreach (var item in value.EnumerateArray())
            pairs.Add(TryReadNamedValue(item, out var pair) ? pair : throw InvalidListValue(propertyName, item, EXPECTATION, whenLeftOut));

        return pairs;
    }

    /// <summary>
    /// Reads an optional list of groups of names with their values, see NamedArgumentValue.GroupSchema, such as the rows of a table.
    /// </summary>
    /// <remarks>
    /// An empty list says the same as leaving the argument out, while a group without a single pair is refused: it
    /// stands for something, but says nothing about it.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="whenLeftOut">What happens without the argument, completing "Leave it out ...".</param>
    /// <returns>The groups in the order the model named them, each with its pairs; none when it left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is no list, or holds anything but objects with a list of pairs.</exception>
    public static IReadOnlyList<IReadOnlyList<NamedArgumentValue>> ReadOptionalNamedValueGroups(JsonElement arguments, string propertyName, string whenLeftOut)
    {
        const string GROUP_EXPECTATION = $"an object with the list '{NamedArgumentValue.VALUES_PROPERTY}', which holds at least one object";
        const string EXPECTATION = $"an object whose list '{NamedArgumentValue.VALUES_PROPERTY}' holds objects with the strings '{NamedArgumentValue.NAME_PROPERTY}', which is not empty, and '{NamedArgumentValue.VALUE_PROPERTY}'";
        if (!TryGetArgument(arguments, propertyName, out var value))
            return [];

        if (value.ValueKind is not JsonValueKind.Array)
            throw InvalidArgument(propertyName, value, "a list of objects", whenLeftOut);

        var groups = new List<IReadOnlyList<NamedArgumentValue>>(value.GetArrayLength());
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind is not JsonValueKind.Object || !item.TryGetProperty(NamedArgumentValue.VALUES_PROPERTY, out var values) || values.ValueKind is not JsonValueKind.Array || values.GetArrayLength() == 0)
                throw InvalidListValue(propertyName, item, GROUP_EXPECTATION, whenLeftOut);

            var pairs = new List<NamedArgumentValue>(values.GetArrayLength());
            foreach (var pairItem in values.EnumerateArray())
                pairs.Add(TryReadNamedValue(pairItem, out var pair) ? pair : throw InvalidListValue(propertyName, pairItem, EXPECTATION, whenLeftOut));

            groups.Add(pairs);
        }

        return groups;
    }

    private static bool TryReadNamedValue(JsonElement item, [NotNullWhen(true)] out NamedArgumentValue? pair)
    {
        pair = null;
        if (item.ValueKind is not JsonValueKind.Object
            || !item.TryGetProperty(NamedArgumentValue.NAME_PROPERTY, out var nameValue) || !TryGetText(nameValue, out var name) || string.IsNullOrWhiteSpace(name)
            || !item.TryGetProperty(NamedArgumentValue.VALUE_PROPERTY, out var textValue) || !TryGetText(textValue, out var text) || text.Contains('\0'))
            return false;

        pair = new(name.Trim(), text);
        return true;
    }

    /// <summary>
    /// Looks up an argument, treating null the same as leaving it out.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="value">What the model passed for it.</param>
    /// <returns>False when the model left the argument out.</returns>
    public static bool TryGetArgument(JsonElement arguments, string propertyName, out JsonElement value) =>
        arguments.TryGetProperty(propertyName, out value) && value.ValueKind is not JsonValueKind.Null;

    private static string ReadString(string propertyName, JsonElement value, string? whenLeftOut) => ReadUntrimmedString(propertyName, value, whenLeftOut).Trim();

    private static string ReadUntrimmedString(string propertyName, JsonElement value, string? whenLeftOut)
    {
        if (value.ValueKind is not JsonValueKind.String)
            throw InvalidArgument(propertyName, value, "a string", whenLeftOut);

        return TryGetText(value, out var text) ? text : throw Refusal($"Argument '{propertyName}' must be a valid text, but holds only one half of a character, such as an emoji, which JSON escapes in two halves.", whenLeftOut);
    }

    /// <summary>
    /// Reads the text of a JSON string.
    /// </summary>
    /// <remarks>
    /// JSON may escape one half of a character beyond U+FFFF without the other one, e.g., when a model stopped in the
    /// middle of an emoji. That is valid JSON, but no text.
    /// </remarks>
    /// <param name="value">The JSON value, as the model passed it.</param>
    /// <param name="text">The text; null when the method returns false.</param>
    /// <returns>False for any other JSON value, and for a string which is no valid text.</returns>
    public static bool TryGetText(JsonElement value, [NotNullWhen(true)] out string? text)
    {
        text = null;
        if (value.ValueKind is not JsonValueKind.String)
            return false;

        try
        {
            text = value.GetString();
            return text is not null;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static int ReadPositiveInt(string propertyName, JsonElement value, string? whenLeftOut)
    {
        if (value.ValueKind is not JsonValueKind.Number || !value.TryGetInt32(out var intValue) || intValue <= 0)
            throw InvalidArgument(propertyName, value, "a positive integer", whenLeftOut);

        return intValue;
    }

    private static void CheckLine(string propertyName, string text, int maxCharacters, string? whenLeftOut)
    {
        if (text.Length > maxCharacters)
            throw Refusal($"Argument '{propertyName}' must be at most {maxCharacters} characters long, but had {text.Length}.", whenLeftOut);

        if (text.Any(char.IsControl))
            throw Refusal($"Argument '{propertyName}' must not contain control characters such as line breaks. Write it as a single line.", whenLeftOut);
    }

    private static bool TryReadChoice(JsonElement value, IReadOnlyCollection<string> allowedValues, [NotNullWhen(true)] out string? choice)
    {
        choice = TryGetText(value, out var text) ? text.Trim() : null;
        return choice is not null && allowedValues.Contains(choice, StringComparer.Ordinal);
    }

    /// <summary>
    /// Builds the refusal of an argument the model passed wrongly.
    /// </summary>
    /// <param name="propertyName">The argument.</param>
    /// <param name="value">What the model passed, as it arrived.</param>
    /// <param name="expectation">What the argument must be, completing "must be ...".</param>
    /// <param name="whenLeftOut">What happens without the argument, completing "Leave it out ...", or null for a required one.</param>
    private static ArgumentException InvalidArgument(string propertyName, JsonElement value, string expectation, string? whenLeftOut) =>
        Refusal($"Argument '{propertyName}' must be {expectation}, but was {Echo(value)}.", whenLeftOut);

    /// <summary>
    /// Builds the refusal of a list the model passed with a wrong value in it.
    /// </summary>
    /// <remarks>
    /// Only the wrong value is repeated back, not the whole list: the model has to find out which
    /// of its values the tool means.
    /// </remarks>
    private static ArgumentException InvalidListValue(string propertyName, JsonElement item, string expectation, string? whenLeftOut) =>
        Refusal($"Every value of argument '{propertyName}' must be {expectation}, but one was {Echo(item)}.", whenLeftOut);

    private static ArgumentException Refusal(string message, string? whenLeftOut) => new(whenLeftOut is null ? message : $"{message} Leave it out {whenLeftOut}.");

    /// <summary>
    /// What a refusal repeats back of a value the model passed wrongly: its JSON, up to MAX_ARGUMENT_ECHO_LENGTH.
    /// </summary>
    /// <param name="value">The JSON value, as the model passed it.</param>
    public static string Echo(JsonElement value) => value.GetRawText().Shorten(MAX_ARGUMENT_ECHO_LENGTH);
}