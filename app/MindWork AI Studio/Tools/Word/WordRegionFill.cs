namespace AIStudio.Tools.Word;

/// <summary>
/// What replaces one region of the body of a Word template.
/// </summary>
/// <param name="Blocks">The blocks of the content, by their indexes and in their order, for a region in which the content runs as it comes; empty for aligned columns.</param>
/// <param name="Rows">The rows of a region of aligned columns, each with one short Markdown text per column; empty for any other region.</param>
public sealed record WordRegionFill(IReadOnlyList<int> Blocks, IReadOnlyList<IReadOnlyList<string>> Rows);