namespace AIStudio.Tools.TemplatePlaceholders;

/// <summary>
/// An area of the help which shows the catalog of placeholders to users, e.g., meetings and minutes.
/// </summary>
/// <param name="Title">The title of the area, in the language of the user.</param>
/// <param name="Rows">The rows of the area.</param>
public sealed record PlaceholderHelpArea(string Title, IReadOnlyList<PlaceholderHelpRow> Rows);