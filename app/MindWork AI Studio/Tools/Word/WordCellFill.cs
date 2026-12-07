namespace AIStudio.Tools.Word;

/// <summary>
/// What goes into one cell of a row of aligned columns in a Word template.
/// </summary>
/// <param name="Blocks">The blocks of the content or those written anew which the cell takes word for word, in their order.</param>
/// <param name="Markdown">The Markdown which the AI task wrote for the cell, which follows the blocks; empty for none.</param>
public sealed record WordCellFill(IReadOnlyList<WordBlockReference> Blocks, string Markdown);