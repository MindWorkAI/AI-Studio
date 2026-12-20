using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.TemplatePlaceholders;

/// <summary>
/// The words with which a check of a template tells its author where a placeholder lies which AI Studio cannot fill.
/// </summary>
public static class PlaceholderIssueExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(PlaceholderIssueExtensions).Namespace, nameof(PlaceholderIssueExtensions));

    /// <param name="issue">The placeholder which AI Studio cannot fill.</param>
    extension(PlaceholderIssue issue)
    {
        /// <summary>
        /// Where the template holds the placeholder, in the language of the user, e.g., "Slide 3".
        /// </summary>
        public string PlaceDescription => issue.Place switch
        {
            PlaceholderPlace.BODY => TB("Text of the document"),
            PlaceholderPlace.TABLE_ROW => issue.Number is { } row ? string.Format(I18N.I.Culture, TB("Table, row {0}"), row) : TB("Table"),
            PlaceholderPlace.TEXT_BOX => TB("Text box"),
            PlaceholderPlace.HEADER_OR_FOOTER => TB("Header or footer"),
            PlaceholderPlace.NOTE => TB("Footnote or endnote"),
            PlaceholderPlace.CONTENT_CONTROL_ROW => TB("Table row within a content control"),
            PlaceholderPlace.SLIDE => issue.Number is { } slide ? string.Format(I18N.I.Culture, TB("Slide {0}"), slide) : TB("Slide"),
            PlaceholderPlace.LAYOUT => issue.PlaceName is { Length: > 0 } layout ? string.Format(TB("Slide layout '{0}'"), layout) : TB("Slide layout"),
            PlaceholderPlace.MASTER => TB("Slide master"),

            _ => TB("Unknown place"),
        };
    }
}