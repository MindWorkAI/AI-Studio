using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.TemplatePlaceholders;

/// <summary>
/// The words with which a check of a template tells its author why AI Studio cannot fill a placeholder.
/// </summary>
public static class PlaceholderIssueKindExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(PlaceholderIssueKindExtensions).Namespace, nameof(PlaceholderIssueKindExtensions));

    /// <param name="kind">Why AI Studio cannot fill the placeholder.</param>
    extension(PlaceholderIssueKind kind)
    {
        /// <summary>
        /// Why AI Studio cannot fill the placeholder, in the language of the user.
        /// </summary>
        public string Description => kind switch
        {
            PlaceholderIssueKind.UNKNOWN_NAME => TB("AI Studio knows no placeholder of this name, e.g., because of a typing error."),
            PlaceholderIssueKind.NOT_PLAIN_TEXT => TB("The placeholder is no plain text, e.g., it lies across a link, a line break, a tracked change, or a field."),
            PlaceholderIssueKind.NOT_ALONE => TB("The placeholder has to stand alone in its paragraph, or alone in the prompt text of a slide layout."),
            PlaceholderIssueKind.OUTSIDE_BODY => TB("The placeholder takes parts of the content or makes a table of contents, so it has to stand in the text of the document, not in a header or a footer."),
            PlaceholderIssueKind.CONTENT_TWICE => TB("Another placeholder of the same name takes the parts of the content already."),
            PlaceholderIssueKind.OUTSIDE_ROW => TB("The placeholder is a field of a table row, so it has to stand in a row of a table in the text of the document."),
            PlaceholderIssueKind.SEVERAL_COLLECTIONS => TB("The row holds fields of another kind of entry already, e.g., of agenda items and of tasks."),
            PlaceholderIssueKind.SEVERAL_ROWS => TB("Another row holds the fields of the same kind of entry already."),
            PlaceholderIssueKind.NOT_SUPPORTED => TB("The template cannot take this placeholder there, e.g., a table of contents or a field of a table row on a slide."),
            PlaceholderIssueKind.LOOKS_LIKE_A_PLACEHOLDER => TB("This looks like a placeholder but is none, so AI Studio leaves it as it is. A name consists of the letters A to Z and digits, starts with a letter, and separates its parts with dots, e.g., meeting.date."),

            _ => TB("AI Studio cannot fill this placeholder."),
        };
    }
}