using System.Collections.Frozen;
using System.Text;

namespace AIStudio.Tools.TextSearch;

/// <summary>
/// Splits texts into the words by which the word search compares them.
/// </summary>
/// <remarks>
/// Good enough for short texts in English and German, the languages of the app, such as the names and descriptions of
/// tools: it drops the words which say nothing about what somebody looks for, and cuts the common endings, so that
/// "mails" finds "mail" and "Tabellen" finds "Tabelle". What remains is not always a word of the language, which does
/// not matter, since both sides are cut alike.
/// </remarks>
public static class SearchWords
{
    /// <summary>
    /// How many letters have to remain once an ending is cut, so that short words keep their meaning.
    /// </summary>
    private const int MINIMUM_STEM_LENGTH = 4;

    /// <summary>
    /// Endings to cut after the plural has been resolved, the longest first.
    /// </summary>
    private static readonly string[] ENDINGS = ["ing", "en", "er", "e", "n"];

    /// <summary>
    /// Words which say nothing about what somebody looks for.
    /// </summary>
    private static readonly FrozenSet<string> IGNORED_WORDS = FrozenSet.ToFrozenSet(
    [
        "about", "after", "all", "also", "an", "and", "any", "are", "as", "at", "be", "before", "by", "can", "do", "does", "each", "for", "from", "get", "has", "have", "how", "if", "in", "into", "is", "it", "its",
        "me", "my", "need", "no", "not", "of", "on", "or", "our", "out", "please", "so", "some", "something", "that", "the", "their", "them", "then", "there", "these", "they", "this", "to", "tool", "tools", "use",
        "user", "want", "was", "we", "what", "when", "where", "which", "who", "with", "you", "your",
        "alle", "als", "am", "auch", "auf", "aus", "bei", "bitte", "das", "dass", "dem", "den", "der", "des", "die", "durch", "ein", "eine", "einem", "einen", "einer", "eines", "er", "es", "für", "hat", "ich",
        "ihr", "ihre", "ihrem", "ihren", "ihrer", "im", "ist", "kann", "ki", "mein", "meine", "meinem", "meinen", "meiner", "mich", "mir", "mit", "nach", "nicht", "oder", "sich", "sie", "sind", "über", "um", "und",
        "uns", "unser", "unsere", "vom", "von", "vor", "was", "welche", "wenn", "werden", "wie", "wird", "wo", "zu", "zum", "zur",
    ], StringComparer.Ordinal);

    /// <summary>
    /// The words of a text, in their order, without the ignored ones.
    /// </summary>
    /// <param name="text">The text to split.</param>
    /// <returns>The words, cut to what they are compared by.</returns>
    public static IReadOnlyList<string> Split(string text)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        var previous = '\0';

        // An umlaut may arrive as a letter and a mark, depending on where the text comes from:
        foreach (var character in text.Normalize(NormalizationForm.FormC))
        {
            // The name of a parameter may join its words by capital letters, such as spaceKey:
            if (char.IsUpper(character) && char.IsLower(previous))
                AddWord();

            if (char.IsLetterOrDigit(character))
                word.Append(char.ToLowerInvariant(character));
            else
                AddWord();

            previous = character;
        }

        AddWord();
        return words;

        void AddWord()
        {
            var found = word.ToString();
            word.Clear();

            // A single letter is what an abbreviation such as "e.g." or a name such as "E-Mail" leaves behind:
            if (found.Length > 1 && !IGNORED_WORDS.Contains(found))
                words.Add(CutEnding(found));
        }
    }

    private static string CutEnding(string word)
    {
        var singular = CutPlural(word);
        foreach (var ending in ENDINGS)
            if (singular.Length >= ending.Length + MINIMUM_STEM_LENGTH && singular.EndsWith(ending, StringComparison.Ordinal))
                return singular[..^ending.Length];

        return singular;
    }

    private static string CutPlural(string word)
    {
        if (word.Length < MINIMUM_STEM_LENGTH || !word.EndsWith('s'))
            return word;

        if (word.EndsWith("ies", StringComparison.Ordinal))
            return $"{word[..^3]}y";

        if (word.EndsWith("xes", StringComparison.Ordinal) || word.EndsWith("ches", StringComparison.Ordinal) || word.EndsWith("shes", StringComparison.Ordinal) || word.EndsWith("sses", StringComparison.Ordinal))
            return word[..^2];

        // Neither "address" nor "status" nor "analysis" is a plural:
        return word[^2] is 's' or 'u' or 'i' ? word : word[..^1];
    }
}