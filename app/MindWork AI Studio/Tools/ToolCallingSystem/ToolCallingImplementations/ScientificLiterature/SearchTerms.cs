using System.Text;
using System.Text.RegularExpressions;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// Takes the query of a search for scientific literature apart into the words and phrases it asks for.
/// </summary>
/// <remarks>
/// Every database has a query language of its own, and a model likes to use the one it knows best, such as
/// <c>au:Einstein AND ti:relativity</c>. Another database would look for these signs as words, find nothing, and nobody
/// would know why. So a query holds words and phrases in quotation marks only; whatever else a model may ask for is an
/// argument of its own. What looks like a query language is refused with a hint instead of being guessed at.
/// </remarks>
internal static partial class SearchTerms
{
    private const int MAX_TERMS = 20;

    /// <summary>
    /// Takes a query apart.
    /// </summary>
    /// <param name="argumentName">The name of the argument which holds the query, for a refusal.</param>
    /// <param name="query">The query, as the model wrote it.</param>
    /// <returns>The words and phrases, at least one. A phrase holds spaces, see PublicationQuery.Terms.</returns>
    /// <exception cref="ArgumentException">The query holds something else than words and phrases, or too many of them.</exception>
    public static IReadOnlyList<string> Parse(string argumentName, string query)
    {
        // The same letter may come as one code point or as two, and a database may know only the first:
        var sections = TypographicQuotationMark().Replace(query.Normalize(NormalizationForm.FormC), "\"").Split('"');

        // Each phrase has two quotation marks, so the sections outside of them and the phrases take turns:
        if (sections.Length % 2 is 0)
            throw new ArgumentException($"Argument '{argumentName}' has an odd number of quotation marks. Put one before and one behind every phrase.");

        var terms = new List<string>();
        for (var index = 0; index < sections.Length; index++)
        {
            var words = sections[index].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var isPhrase = index % 2 is 1;
            if (isPhrase)
            {
                AddTerm(string.Join(' ', words));
                continue;
            }

            var isFollowedByPhrase = index + 1 < sections.Length && sections[index].Length > 0 && !char.IsWhiteSpace(sections[index][^1]);
            for (var wordIndex = 0; wordIndex < words.Length; wordIndex++)
            {
                Check(argumentName, words[wordIndex], isFollowedByPhrase && wordIndex == words.Length - 1);
                AddTerm(words[wordIndex]);
            }
        }

        return terms.Count switch
        {
            0 => throw new ArgumentException($"Argument '{argumentName}' must hold at least one word to search for."),
            > MAX_TERMS => throw new ArgumentException($"Argument '{argumentName}' must hold at most {MAX_TERMS} words and phrases, but had {terms.Count}. Every one of them has to occur in a publication, so use only the most important ones."),
            _ => terms,
        };

        void AddTerm(string term)
        {
            // A lone sign, such as a dash between two words, is nothing a publication could hold:
            if (term.EnumerateRunes().Any(Rune.IsLetterOrDigit))
                terms.Add(term);
        }
    }

    /// <summary>
    /// Refuses a word which belongs to a query language.
    /// </summary>
    /// <param name="argumentName">The name of the argument which holds the query.</param>
    /// <param name="word">The word.</param>
    /// <param name="isFollowedByPhrase">Whether a phrase follows the word without a space, as in <c>au:"Albert Einstein"</c>.</param>
    private static void Check(string argumentName, string word, bool isFollowedByPhrase)
    {
        if (word is "AND" or "OR" or "NOT" or "ANDNOT")
            throw new ArgumentException($"Argument '{argumentName}' takes no operators such as '{word}'. Every word and phrase has to occur anyway. Search several times to find alternatives.");

        // A colon with nothing behind it is a part of the text, as in "One for all: a survey":
        if (FieldName().Match(word) is { Success: true } fieldName && (isFollowedByPhrase || fieldName.Length < word.Length))
            throw new ArgumentException($"Argument '{argumentName}' takes no field names such as '{fieldName.Value}'. Write only the words to search for. The name of an author and the years have arguments of their own.");

        if (Wildcard().IsMatch(word))
            throw new ArgumentException($"Argument '{argumentName}' takes no wildcards such as in '{word}'. Write whole words.");

        if (Exclusion().IsMatch(word))
            throw new ArgumentException($"Argument '{argumentName}' cannot exclude words, as '{word}' would. Every word has to occur in a publication.");
    }

    [GeneratedRegex("[“”„‟«»]")]
    private static partial Regex TypographicQuotationMark();

    [GeneratedRegex("^(ti|title|intitle|au|author|inauthor|abs|abstract|co|comment|jr|journal|venue|cat|category|subject|rn|id|doi|year|date|submittedDate|lastUpdatedDate|all):", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FieldName();

    // At least three letters, so that the algorithm A* stays a word:
    [GeneratedRegex(@"^\p{L}{3,}\*$")]
    private static partial Regex Wildcard();

    [GeneratedRegex(@"^-\p{L}")]
    private static partial Regex Exclusion();
}