namespace AIStudio.AIOperations.DocumentTemplateFilling;

/// <summary>
/// A block which a model writes anew so that the content fits a Word template, e.g., a table split into the statements
/// which the template asks for.
/// </summary>
public sealed record RewrittenBlockAnswer
{
    /// <summary>
    /// The ID of the block, e.g., "N1", by which the regions and slots name it.
    /// </summary>
    public string? Id { get; set; }

    /// <summary>
    /// The IDs of the blocks of the content which the block takes the place of, e.g., "C4".
    /// </summary>
    public List<string?>? Replaces { get; set; }

    /// <summary>
    /// The Markdown of the block.
    /// </summary>
    public string? Markdown { get; set; }
}