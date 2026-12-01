namespace AIStudio.Tools.Word;

/// <summary>
/// What replaces one region of the body of a Word template.
/// </summary>
/// <param name="FirstBlock">The index of the first block of the region among the blocks of the body of the template, starting with 0.</param>
/// <param name="LastBlock">The index of the last block of the region among the blocks of the body of the template.</param>
/// <param name="Blocks">The blocks of the content or those written anew, in their order, for a region in which the content runs as it comes; empty for aligned columns.</param>
/// <param name="Rows">The rows of a region of aligned columns, each with one short Markdown text per column; null for a region in which the content runs as it comes.</param>
public sealed record WordRegionFill(int FirstBlock, int LastBlock, IReadOnlyList<WordBlockReference> Blocks, IReadOnlyList<IReadOnlyList<string>>? Rows);