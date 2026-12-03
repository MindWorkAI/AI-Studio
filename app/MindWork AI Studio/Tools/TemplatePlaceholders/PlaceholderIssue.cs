namespace AIStudio.Tools.TemplatePlaceholders;

/// <summary>
/// A placeholder of a template which AI Studio cannot fill, and why.
/// </summary>
/// <param name="Kind">Why AI Studio cannot fill it.</param>
/// <param name="Name">The name as the template writes it, e.g., "meeting.dat".</param>
/// <param name="Place">Where the template holds it.</param>
/// <param name="Number">The number of the row of a table or of a slide, starting with 1; null where no number tells the place.</param>
public sealed record PlaceholderIssue(PlaceholderIssueKind Kind, string Name, PlaceholderPlace Place, int? Number = null);