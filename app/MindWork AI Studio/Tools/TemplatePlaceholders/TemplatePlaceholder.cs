namespace AIStudio.Tools.TemplatePlaceholders;

/// <summary>
/// A placeholder of AI Studio which authors write into their document templates, e.g., <c>{{meeting.date}}</c>.
/// </summary>
/// <remarks>
/// The name is a contract with every template which uses it, so it never changes, see PlaceholderCatalog.
/// </remarks>
/// <param name="Name">The name, e.g., "meeting.date", as the catalog spells it.</param>
/// <param name="Kind">What kind of value the placeholder takes.</param>
/// <param name="Description">What the placeholder holds, in English, for the model which fills it, e.g., "the date of the meeting, session, or event".</param>
public sealed record TemplatePlaceholder(string Name, TemplatePlaceholderKind Kind, string Description);