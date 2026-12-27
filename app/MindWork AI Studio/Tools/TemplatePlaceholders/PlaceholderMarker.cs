namespace AIStudio.Tools.TemplatePlaceholders;

/// <summary>
/// A placeholder as a text of a template writes it, e.g., <c>{{ meeting.date }}</c>.
/// </summary>
/// <param name="Start">Where the marker starts in the text, at its first brace.</param>
/// <param name="Length">How many characters the marker takes, both pairs of braces included.</param>
/// <param name="Name">The name as the text writes it, without the spaces around it, e.g., "Meeting.Date".</param>
/// <param name="Placeholder">The placeholder of the catalog with this name; null for a name the catalog does not know.</param>
public readonly record struct PlaceholderMarker(int Start, int Length, string Name, TemplatePlaceholder? Placeholder)
{
    /// <summary>
    /// Where the marker ends in the text, after its last brace.
    /// </summary>
    public int End => this.Start + this.Length;
}