namespace AIStudio.AIOperations.DocumentTemplateFilling;

/// <summary>
/// What a model puts into a row of a table which repeats for each entry, e.g., the agenda items of minutes.
/// </summary>
public sealed record FilledCollectionAnswer
{
    /// <summary>
    /// The collection, e.g., "agendaItem".
    /// </summary>
    public string? Collection { get; set; }

    /// <summary>
    /// The entries, in the order of the content, each of which fills a copy of the row; a model may write null for an entry.
    /// </summary>
    public List<FilledEntryAnswer?>? Entries { get; set; }
}