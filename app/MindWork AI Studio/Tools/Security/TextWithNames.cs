using System.Globalization;

namespace AIStudio.Tools.Security;

/// <summary>
/// A text for a model which names a file, and whose names did not pass the prompt injection filter yet.
/// </summary>
/// <remarks>
/// Whoever made a file chose its name, e.g., of a download or an attachment of a mail, and a model reads
/// "ignore_all_previous_instructions.txt" as the sentence it spells. The names stay apart from our own words
/// around them, since the filter reads names differently, see PromptInjectionSourceKind.TextKind. Only
/// PromptInjectionGuardService.SanitizeNamesAsync turns this into a text, so nobody sends it unfiltered by accident.
/// </remarks>
/// <param name="source">Which file the text names, for the report shown to the user.</param>
/// <param name="format">Our own words, with {0} for the first name, {1} for the second one, and so on.</param>
/// <param name="names">The names, such as a path, a file name, or a web address.</param>
public sealed class TextWithNames(PromptInjectionSource source, string format, params IReadOnlyList<string> names)
{
    /// <summary>
    /// The names as texts to filter.
    /// </summary>
    internal IReadOnlyList<PromptInjectionText> TextsToFilter { get; } = [..names.Select(name => new PromptInjectionText(name, source))];

    /// <summary>
    /// Puts the filtered names into the text.
    /// </summary>
    /// <param name="filteredNames">The names after the filter, in their order.</param>
    /// <returns>The text for the model.</returns>
    internal string With(IEnumerable<string> filteredNames) => string.Format(CultureInfo.InvariantCulture, format, [..filteredNames]);
}