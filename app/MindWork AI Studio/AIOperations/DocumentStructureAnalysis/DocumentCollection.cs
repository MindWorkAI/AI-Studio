namespace AIStudio.AIOperations.DocumentStructureAnalysis;

/// <summary>
/// A row of a table of a prepared template which repeats for each entry, e.g., for each agenda item of minutes.
/// </summary>
/// <remarks>
/// The fields of the row are placeholders of one collection of the catalog, e.g., <c>{{agendaItem.title}}</c> and
/// <c>{{agendaItem.actions}}</c>. Each entry fills a copy of the row; every other row of the table stays.
/// </remarks>
public sealed record DocumentCollection
{
    /// <summary>
    /// The collection, as the catalog spells it, e.g., "agendaItem".
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// The ID of the block of the table, e.g., "B12".
    /// </summary>
    public string Block { get; set; } = string.Empty;

    /// <summary>
    /// The number of the row which repeats, starting with 1.
    /// </summary>
    public int Row { get; set; }

    /// <summary>
    /// The fields of the row, in the order of the row.
    /// </summary>
    public List<DocumentPlaceholder> Fields { get; set; } = [];
}