using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.TemplatePlaceholders;

/// <summary>
/// The words with which the help of the placeholders shows a kind of value to users.
/// </summary>
public static class TemplatePlaceholderKindExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(TemplatePlaceholderKindExtensions).Namespace, nameof(TemplatePlaceholderKindExtensions));

    /// <param name="kind">The kind of value.</param>
    extension(TemplatePlaceholderKind kind)
    {
        /// <summary>
        /// The name of the kind, in the language of the user, e.g., "Date".
        /// </summary>
        public string Name => kind switch
        {
            TemplatePlaceholderKind.TEXT => TB("Text"),
            TemplatePlaceholderKind.LINES => TB("Lines"),
            TemplatePlaceholderKind.LIST => TB("List"),
            TemplatePlaceholderKind.DATE => TB("Date"),
            TemplatePlaceholderKind.TIME => TB("Time"),
            TemplatePlaceholderKind.NUMBER => TB("Number"),
            TemplatePlaceholderKind.CONTENT => TB("Content"),
            TemplatePlaceholderKind.GENERATED => TB("Automatic"),

            _ => TB("Unknown"),
        };

        /// <summary>
        /// What a placeholder of the kind takes, in the language of the user.
        /// </summary>
        public string Description => kind switch
        {
            TemplatePlaceholderKind.TEXT => TB("One line, e.g., a subject."),
            TemplatePlaceholderKind.LINES => TB("Several lines, e.g., a postal address."),
            TemplatePlaceholderKind.LIST => TB("Entries such as names: within a sentence separated by commas, alone in a paragraph one per line."),
            TemplatePlaceholderKind.DATE => TB("A date, written in the language of the document."),
            TemplatePlaceholderKind.TIME => TB("A time of day, written in the language of the document."),
            TemplatePlaceholderKind.NUMBER => TB("A number or an amount, as the content writes it."),
            TemplatePlaceholderKind.CONTENT => TB("Parts of the content, taken over word for word. The placeholder stands alone in its paragraph, its table cell, or its text box."),
            TemplatePlaceholderKind.GENERATED => TB("AI Studio makes it itself, without the AI, e.g., the table of contents of a Word document."),

            _ => TB("Unknown"),
        };
    }
}