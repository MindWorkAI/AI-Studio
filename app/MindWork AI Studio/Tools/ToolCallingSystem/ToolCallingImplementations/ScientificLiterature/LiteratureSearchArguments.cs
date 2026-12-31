using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// The arguments of a search for scientific literature: what the model reads about them, and how the tool reads them.
/// </summary>
internal static partial class LiteratureSearchArguments
{
    /// <summary>
    /// The last page of the results a search reaches. Whoever needs more has to search for something narrower.
    /// </summary>
    public const int MAX_PAGE = 10;

    private const string QUERY_ARGUMENT = "query";
    private const string SORT_ARGUMENT = "sort";
    private const string AUTHOR_ARGUMENT = "author";
    private const string FROM_YEAR_ARGUMENT = "from_year";
    private const string TO_YEAR_ARGUMENT = "to_year";
    private const string PAGE_ARGUMENT = "page";

    private const string SORT_RELEVANCE = "relevance";
    private const string SORT_NEWEST = "newest";

    private const int MAX_QUERY_CHARACTERS = 300;
    private const int MAX_AUTHOR_CHARACTERS = 100;

    /// <summary>
    /// The years a search takes. Earlier ones are no years of scientific journals, but typing errors.
    /// </summary>
    private const int MIN_YEAR = 1600;
    private const int MAX_YEAR = 2100;

    private static readonly string[] SORT_VALUES = [SORT_RELEVANCE, SORT_NEWEST];

    /// <summary>
    /// Describes the arguments for the model.
    /// </summary>
    public static JsonElement BuildSchema() => ToolParameterSchemaBuilder.Create()
        .RequiredString(QUERY_ARGUMENT, $"The words to search for, at most {MAX_QUERY_CHARACTERS} characters. All of them have to occur in the title, the abstract, or the other details of a publication, so use few words, in English unless the literature is written in another language. Put a phrase in quotation marks, such as \"active retrieval\" language models. Field names, operators such as OR, and wildcards do not work.")
        .RequiredEnum(SORT_ARGUMENT, $"Which publications come first: '{SORT_RELEVANCE}' for the best matches, '{SORT_NEWEST}' for the latest ones.", SORT_VALUES)
        .OptionalString(AUTHOR_ARGUMENT, "Optional: the name of one author, such as Jürgen Schmidhuber. Leave it out for the publications of every author.")
        .OptionalInteger(FROM_YEAR_ARGUMENT, "Optional: the first year in which the publications appeared, such as 2023.")
        .OptionalInteger(TO_YEAR_ARGUMENT, "Optional: the last year in which the publications appeared.")
        .OptionalInteger(PAGE_ARGUMENT, $"Optional: the page of the results, from 1 to {MAX_PAGE}. Leave it out for the first one.")
        .Build();

    /// <summary>
    /// Reads and checks the arguments of a search.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="pageSize">How many publications a page holds, which the settings decide.</param>
    /// <returns>What to search for.</returns>
    /// <exception cref="ArgumentException">An argument is missing or invalid.</exception>
    public static PublicationQuery Read(JsonElement arguments, int pageSize)
    {
        var fromYear = ReadYear(arguments, FROM_YEAR_ARGUMENT, "to have no first year");
        var toYear = ReadYear(arguments, TO_YEAR_ARGUMENT, "to have no last year");
        if (fromYear > toYear)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Argument '{FROM_YEAR_ARGUMENT}' must not be later than '{TO_YEAR_ARGUMENT}', but was {fromYear} instead of {toYear} or earlier."));

        return new PublicationQuery
        {
            Terms = SearchTerms.Parse(QUERY_ARGUMENT, ReadQueryText(arguments)),
            Sort = ToolArgumentReader.ReadRequiredChoice(arguments, SORT_ARGUMENT, SORT_VALUES) is SORT_NEWEST ? PublicationSort.NEWEST : PublicationSort.RELEVANCE,
            Author = ReadAuthor(arguments),
            FromYear = fromYear,
            ToYear = toYear,
            Page = ToolArgumentReader.ReadOptionalInt(arguments, PAGE_ARGUMENT, 1, MAX_PAGE, "to get the first page") ?? 1,
            PageSize = pageSize,
        };
    }

    /// <summary>
    /// Reads the query as the model wrote it, for the user who confirms the search.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    public static string ReadQueryText(JsonElement arguments) => ToolArgumentReader.ReadRequiredLine(arguments, QUERY_ARGUMENT, MAX_QUERY_CHARACTERS);

    /// <summary>
    /// Reads the name of the author, and brings the given name to the front.
    /// </summary>
    /// <remarks>
    /// Many databases and reference lists write the surname first, and a model copies it from there.
    /// </remarks>
    private static string? ReadAuthor(JsonElement arguments)
    {
        const string EXPECTATION = $"Argument '{AUTHOR_ARGUMENT}' must be the name of one author, such as Jürgen Schmidhuber.";
        var text = ToolArgumentReader.ReadOptionalLine(arguments, AUTHOR_ARGUMENT, MAX_AUTHOR_CHARACTERS, "to search for the publications of every author")?.Normalize(NormalizationForm.FormC);
        if (text is null)
            return null;

        if (SeveralAuthors().IsMatch(text))
            throw new ArgumentException($"{EXPECTATION} Search several times for the publications of several authors.");

        var parts = text.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length > 2 || !parts.All(part => part.Any(char.IsLetter)) || text.AsSpan().ContainsAny('"', ':'))
            throw new ArgumentException(EXPECTATION);

        return parts.Length is 2 ? $"{parts[1]} {parts[0]}" : text;
    }

    private static int? ReadYear(JsonElement arguments, string argumentName, string whenLeftOut)
    {
        var year = ToolArgumentReader.ReadOptionalPositiveInt(arguments, argumentName, whenLeftOut);
        return year is null or >= MIN_YEAR and <= MAX_YEAR
            ? year
            : throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Argument '{argumentName}' must be a year such as 2023, but was {year}. Leave it out {whenLeftOut}."));
    }

    // In lowercase only, since "And" is a surname as well:
    [GeneratedRegex(@"[;&]|\s(?:and|und|et al)\b")]
    private static partial Regex SeveralAuthors();
}