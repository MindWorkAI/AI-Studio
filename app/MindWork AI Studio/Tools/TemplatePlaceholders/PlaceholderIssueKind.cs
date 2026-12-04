namespace AIStudio.Tools.TemplatePlaceholders;

/// <summary>
/// Why AI Studio cannot fill a placeholder of a template, as a check of the template reports it.
/// </summary>
public enum PlaceholderIssueKind
{
    /// <summary>
    /// The catalog knows no placeholder of this name, e.g., because of a typing error.
    /// </summary>
    UNKNOWN_NAME,

    /// <summary>
    /// The placeholder is no plain text, e.g., it lies across a link or within the result of a field.
    /// </summary>
    NOT_PLAIN_TEXT,

    /// <summary>
    /// The placeholder takes blocks of the content or makes a table of contents, but shares its paragraph with other text.
    /// </summary>
    NOT_ALONE,

    /// <summary>
    /// The placeholder takes blocks of the content or makes a table of contents, but lies outside the body, e.g., in a header or a footer.
    /// </summary>
    OUTSIDE_BODY,

    /// <summary>
    /// The placeholder takes blocks of the content, but another place of the same name took them already.
    /// </summary>
    CONTENT_TWICE,

    /// <summary>
    /// The placeholder is a field of a row which repeats for each entry, but lies outside a row of a table of the body.
    /// </summary>
    OUTSIDE_ROW,

    /// <summary>
    /// The row holds fields of another collection already, e.g., of agenda items and of tasks.
    /// </summary>
    SEVERAL_COLLECTIONS,

    /// <summary>
    /// Another row holds the fields of the same collection already.
    /// </summary>
    SEVERAL_ROWS,

    /// <summary>
    /// The format cannot take the placeholder there, e.g., a table of contents or a row which repeats on a slide.
    /// </summary>
    NOT_SUPPORTED,

    /// <summary>
    /// The text looks like a placeholder but is none, e.g., <c>{{meeting_date}}</c>, so AI Studio leaves it as it is, see PlaceholderMarkers.FindLookalikes.
    /// </summary>
    LOOKS_LIKE_A_PLACEHOLDER,
}