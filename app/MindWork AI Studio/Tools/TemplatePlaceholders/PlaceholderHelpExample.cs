namespace AIStudio.Tools.TemplatePlaceholders;

/// <summary>
/// An example of the help which shows users how a template uses placeholders, e.g., the head of a letter.
/// </summary>
/// <param name="Code">The text of the template, one paragraph per line, with "|" between the cells of a table.</param>
/// <param name="Explanation">What the example shows, in the language of the user.</param>
public sealed record PlaceholderHelpExample(string Code, string Explanation);