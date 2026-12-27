namespace AIStudio.Tools.TemplatePlaceholders;

/// <summary>
/// Where a template holds a placeholder, as a check of the template tells its author.
/// </summary>
public enum PlaceholderPlace
{
    /// <summary>
    /// The text of a Word document.
    /// </summary>
    BODY,

    /// <summary>
    /// A row of a table in the text of a Word document.
    /// </summary>
    TABLE_ROW,

    /// <summary>
    /// A text box in the text of a Word document.
    /// </summary>
    TEXT_BOX,

    /// <summary>
    /// A header or footer of a Word document.
    /// </summary>
    HEADER_OR_FOOTER,

    /// <summary>
    /// A footnote or an endnote of a Word document.
    /// </summary>
    NOTE,

    /// <summary>
    /// A row of a table within a content control of a Word document, e.g., one of Word's repeating sections.
    /// </summary>
    CONTENT_CONTROL_ROW,

    /// <summary>
    /// A slide of a PowerPoint template.
    /// </summary>
    SLIDE,

    /// <summary>
    /// A slide layout of a PowerPoint template.
    /// </summary>
    LAYOUT,

    /// <summary>
    /// A slide master of a PowerPoint template.
    /// </summary>
    MASTER,
}