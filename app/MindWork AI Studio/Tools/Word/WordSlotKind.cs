namespace AIStudio.Tools.Word;

/// <summary>
/// How a Word template marks a place which an export may fill, e.g., the date of a letter.
/// </summary>
public enum WordSlotKind
{
    /// <summary>
    /// A form field of the older kind, which Word inserts from the legacy tools: text, a check box, or a list.
    /// </summary>
    FORM_FIELD,

    /// <summary>
    /// A content control: text, rich text, a date, a list, or a check box.
    /// </summary>
    CONTENT_CONTROL,

    /// <summary>
    /// A field whose result an export may set, e.g., a document property, a date, or a merge field.
    /// </summary>
    FIELD,

    /// <summary>
    /// A bookmark around a value or at an empty place, e.g., where the text of a letter starts.
    /// </summary>
    BOOKMARK,

    /// <summary>
    /// The text of a frame, i.e., of paragraphs placed at a fixed position on the page, without a field or content control in it.
    /// </summary>
    FRAME,

    /// <summary>
    /// A cell of a table next to a cell which labels it, e.g., a table of document properties.
    /// </summary>
    TABLE_CELL,

    /// <summary>
    /// The text of a text box in the body, e.g., the number of a report on its cover page.
    /// </summary>
    TEXT_BOX,

    /// <summary>
    /// A short paragraph in a style of its own, e.g., the subject line or the closing of a letter.
    /// </summary>
    PARAGRAPH,

    /// <summary>
    /// A placeholder of AI Studio which the author wrote into the text, e.g., <c>{{meeting.date}}</c>, see PlaceholderCatalog.
    /// </summary>
    PLACEHOLDER,
}