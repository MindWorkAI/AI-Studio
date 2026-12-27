namespace AIStudio.Tools.TemplatePlaceholders;

/// <summary>
/// A row of the help which shows the catalog of placeholders to users: related placeholders of one kind with a short
/// description, e.g., "sender.email" and "sender.phone".
/// </summary>
/// <param name="Placeholders">The placeholders, in the order the row shows them; all of one kind.</param>
/// <param name="Description">What they hold, in the language of the user.</param>
public sealed record PlaceholderHelpRow(IReadOnlyList<TemplatePlaceholder> Placeholders, string Description)
{
    /// <summary>
    /// The kind of value which the placeholders of the row take.
    /// </summary>
    public TemplatePlaceholderKind Kind => this.Placeholders[0].Kind;

    /// <summary>
    /// Whether the placeholders are fields of a table row which repeats for each entry, e.g., of an agenda item.
    /// </summary>
    public bool IsRowField => PlaceholderCatalog.CollectionOf(this.Placeholders[0].Name) is not null;
}