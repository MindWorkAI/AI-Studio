namespace AIStudio.Tools.Word;

/// <summary>
/// What replaces one region of the body of a Word template.
/// </summary>
/// <remarks>
/// A region of aligned columns which is a single table takes its rows into that table, see WordTableRows; any other
/// region of aligned columns becomes a table of its own, see WordAlignedColumns.
/// </remarks>
/// <param name="FirstBlock">The index of the first block of the region among the blocks of the body of the template, starting with 0.</param>
/// <param name="LastBlock">The index of the last block of the region among the blocks of the body of the template.</param>
/// <param name="Blocks">The blocks of the content or those written anew, in their order, for a region in which the content runs as it comes; empty for aligned columns.</param>
/// <param name="Rows">The rows of a region of aligned columns, each with one cell per column; null for a region in which the content runs as it comes.</param>
/// <param name="KeptRows">How many rows at the top of the table of a region stay as they are, e.g., a row which names the columns; 0 for any other region.</param>
/// <param name="KeptLastRows">How many rows at the end of the table of a region stay as they are, below the rows of the content, e.g., a row with a sum; 0 for any other region.</param>
public sealed record WordRegionFill(int FirstBlock, int LastBlock, IReadOnlyList<WordBlockReference> Blocks, IReadOnlyList<IReadOnlyList<WordCellFill>>? Rows, int KeptRows = 0, int KeptLastRows = 0);