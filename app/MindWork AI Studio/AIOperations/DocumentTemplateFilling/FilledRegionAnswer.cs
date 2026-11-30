namespace AIStudio.AIOperations.DocumentTemplateFilling;

/// <summary>
/// What a model puts into one region of a Word template.
/// </summary>
public sealed record FilledRegionAnswer
{
    /// <summary>
    /// The ID of the region, e.g., "R1".
    /// </summary>
    public string? Region { get; set; }

    /// <summary>
    /// The IDs of the blocks of the content, in their order, for a region in which the content runs as it comes.
    /// </summary>
    public List<string>? Blocks { get; set; }

    /// <summary>
    /// The rows of a region of aligned columns, each with one short Markdown text per column; a model may write null for a row or a cell.
    /// </summary>
    public List<List<string?>?>? Rows { get; set; }
}