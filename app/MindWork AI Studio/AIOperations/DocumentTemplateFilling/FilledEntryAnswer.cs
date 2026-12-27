namespace AIStudio.AIOperations.DocumentTemplateFilling;

/// <summary>
/// What a model puts into one entry of a collection, e.g., one agenda item.
/// </summary>
public sealed record FilledEntryAnswer
{
    /// <summary>
    /// The values of the fields of the entry, as the values of slots, e.g., <c>{"slot": "agendaItem.title", "value": "Budget"}</c>;
    /// a model may write null for a value.
    /// </summary>
    public List<FilledSlotAnswer?>? Values { get; set; }
}