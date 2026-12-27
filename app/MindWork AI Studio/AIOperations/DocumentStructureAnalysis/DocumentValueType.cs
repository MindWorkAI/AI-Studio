namespace AIStudio.AIOperations.DocumentStructureAnalysis;

/// <summary>
/// What kind of value a place of a document template takes.
/// </summary>
public enum DocumentValueType
{
    /// <summary>
    /// A short text on one line, e.g., a name or a subject.
    /// </summary>
    TEXT,

    /// <summary>
    /// A text of several lines, e.g., an address.
    /// </summary>
    MULTILINE_TEXT,

    /// <summary>
    /// A date.
    /// </summary>
    DATE,

    /// <summary>
    /// A number, e.g., an amount or a count.
    /// </summary>
    NUMBER,

    /// <summary>
    /// One entry of the list the place offers.
    /// </summary>
    CHOICE,

    /// <summary>
    /// Whether a check box is checked.
    /// </summary>
    CHECKBOX,

    /// <summary>
    /// The content to export itself, e.g., the text of a letter in a bookmark around its paragraphs.
    /// </summary>
    CONTENT,

    /// <summary>
    /// A time of day, e.g., when a meeting starts.
    /// </summary>
    TIME,

    /// <summary>
    /// Entries such as names, one per line: within a sentence separated by commas, alone in their paragraph one per line.
    /// </summary>
    LIST,
}