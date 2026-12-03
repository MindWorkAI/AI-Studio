using AIStudio.Tools.TemplatePlaceholders;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// The placeholders of the kind GENERATED in Word templates, which AI Studio makes itself, without the AI.
/// </summary>
/// <remarks>
/// Each of them is a field of Word, which Word fills itself. A table of contents takes paragraphs of its own, see
/// WordTableOfContents; every other one is a field within a sentence, which takes the place of its placeholder and
/// the look of the run where it starts. A new placeholder of the kind GENERATED needs its form here, which a test
/// checks.
/// </remarks>
internal static class WordGeneratedPlaceholders
{
    /// <summary>
    /// The form of each placeholder of the kind GENERATED, by its name in the catalog.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, WordGeneratedForm> FORMS = new Dictionary<string, WordGeneratedForm>(StringComparer.Ordinal)
    {
        ["toc"] = WordGeneratedForm.PARAGRAPH,
    };

    /// <summary>
    /// Whether AI Studio makes a placeholder as paragraphs of their own, e.g., a table of contents.
    /// </summary>
    public static bool TakesParagraphs(TemplatePlaceholder placeholder) => placeholder.Kind is TemplatePlaceholderKind.GENERATED && FORMS.GetValueOrDefault(placeholder.Name) is WordGeneratedForm.PARAGRAPH;

    /// <summary>
    /// Whether AI Studio makes a placeholder as a field within a sentence.
    /// </summary>
    public static bool IsField(TemplatePlaceholder placeholder) => placeholder.Kind is TemplatePlaceholderKind.GENERATED && FORMS.GetValueOrDefault(placeholder.Name) is WordGeneratedForm.FIELD;

    /// <summary>
    /// Returns the runs of the field which takes the place of a placeholder within a sentence.
    /// </summary>
    /// <param name="placeholder">The placeholder, one whose form is FIELD.</param>
    /// <param name="look">The look of the run where the placeholder starts.</param>
    /// <returns>The runs; none for a placeholder which is no field.</returns>
    public static List<W.Run> FieldRunsOf(TemplatePlaceholder placeholder, W.RunProperties? look) => placeholder.Name switch
    {
        _ => [],
    };
}