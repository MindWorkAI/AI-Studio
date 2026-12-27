using System.Globalization;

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
    private const string CHAPTER_TITLE = "chapter.title";
    private const string SECTION_TITLE = "section.title";

    /// <summary>
    /// The form of each placeholder of the kind GENERATED, by its name in the catalog.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, WordGeneratedForm> FORMS = new Dictionary<string, WordGeneratedForm>(StringComparer.Ordinal)
    {
        ["toc"] = WordGeneratedForm.PARAGRAPH,
        [CHAPTER_TITLE] = WordGeneratedForm.FIELD,
        [SECTION_TITLE] = WordGeneratedForm.FIELD,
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
    /// <param name="runningHeads">The headings of the content which the running heads show.</param>
    /// <returns>The runs; none for a placeholder which is no field, or when the content lacks what the field shows.</returns>
    public static List<W.Run> FieldRunsOf(TemplatePlaceholder placeholder, W.RunProperties? look, WordRunningHeads runningHeads) => placeholder.Name switch
    {
        CHAPTER_TITLE => StyleReferenceOf(runningHeads.ChapterLevel, runningHeads.Chapter, look),
        SECTION_TITLE => StyleReferenceOf(runningHeads.ChapterLevel + 1, runningHeads.Section, look),

        _ => [],
    };

    /// <summary>
    /// Returns a field which shows the nearest heading of a level, see WordRunningHeads.
    /// </summary>
    /// <remarks>
    /// The field names the heading by its level, as Word itself does for the numbers of chapters in captions, rather
    /// than by the name of its style, which the user interface of Word shows in its own language. Without a heading of
    /// the level, the field would show an error, so the place stays empty.
    /// </remarks>
    private static List<W.Run> StyleReferenceOf(int level, string? heading, W.RunProperties? look) => heading is null ? [] : WordComplexField.RunsOf(string.Create(CultureInfo.InvariantCulture, $" STYLEREF {level} "), heading, look);
}