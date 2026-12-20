namespace AIStudio.Tools.Word;

/// <summary>
/// A row of a table of the body of a Word template which repeats for each entry of a collection, e.g., of agenda items.
/// </summary>
/// <param name="Collection">The collection, as the catalog spells it, e.g., "agendaItem".</param>
/// <param name="Block">The ID of the block of the table, e.g., "B12".</param>
/// <param name="Row">The number of the row, starting with 1.</param>
/// <param name="Fields">The fields of the row, in the order of the row.</param>
internal sealed record WordPlaceholderRow(string Collection, string Block, int Row, List<WordPlaceholderGroup> Fields);