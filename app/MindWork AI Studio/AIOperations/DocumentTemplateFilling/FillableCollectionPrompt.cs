namespace AIStudio.AIOperations.DocumentTemplateFilling;

/// <summary>
/// A row of a table of a prepared template which repeats for each entry, as a model reads it in the prompt.
/// </summary>
public sealed record FillableCollectionPrompt
{
    /// <summary>
    /// The collection, e.g., "agendaItem".
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// The fields of each entry, named by their placeholders, e.g., "agendaItem.title".
    /// </summary>
    public List<FillableSlotPrompt> Fields { get; set; } = [];
}