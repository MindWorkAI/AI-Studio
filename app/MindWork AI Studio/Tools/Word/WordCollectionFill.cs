namespace AIStudio.Tools.Word;

/// <summary>
/// What goes into a row of a table of a prepared Word template which repeats for each entry, e.g., an agenda item.
/// </summary>
/// <param name="Block">The index of the table among the blocks of the body of the template, starting with 0.</param>
/// <param name="Row">The number of the row which repeats, starting with 1.</param>
/// <param name="Entries">The entries in their order, each with the values of its fields by the names of their placeholders, e.g., "agendaItem.title"; a field an entry leaves out stays empty.</param>
public sealed record WordCollectionFill(int Block, int Row, IReadOnlyList<IReadOnlyDictionary<string, WordSlotFill>> Entries);