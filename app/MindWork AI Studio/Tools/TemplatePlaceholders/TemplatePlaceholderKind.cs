namespace AIStudio.Tools.TemplatePlaceholders;

/// <summary>
/// What kind of value a placeholder of a document template takes.
/// </summary>
public enum TemplatePlaceholderKind
{
    /// <summary>
    /// A text of one line, e.g., a subject.
    /// </summary>
    TEXT,

    /// <summary>
    /// A text of several lines, e.g., a postal address.
    /// </summary>
    LINES,

    /// <summary>
    /// Entries such as names: within a sentence separated by commas, alone in their paragraph one per line.
    /// </summary>
    LIST,

    /// <summary>
    /// A date, written in the language of the template.
    /// </summary>
    DATE,

    /// <summary>
    /// A time of day, written in the language of the template.
    /// </summary>
    TIME,

    /// <summary>
    /// A number or an amount, as the content writes it.
    /// </summary>
    NUMBER,

    /// <summary>
    /// Blocks of the content, taken over word for word; the placeholder stands alone in its paragraph.
    /// </summary>
    CONTENT,

    /// <summary>
    /// A value which AI Studio makes itself, without a model, e.g., a table of contents.
    /// </summary>
    GENERATED,
}