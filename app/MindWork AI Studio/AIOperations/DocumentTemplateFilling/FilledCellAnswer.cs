namespace AIStudio.AIOperations.DocumentTemplateFilling;

/// <summary>
/// What a model puts into one cell of a row of aligned columns: blocks of the content, Markdown it writes itself, or both.
/// </summary>
public sealed record FilledCellAnswer
{
    /// <summary>
    /// The IDs of the blocks of the content or of those written anew, in their order, which AI Studio takes over word for word.
    /// </summary>
    public List<string>? Blocks { get; set; }

    /// <summary>
    /// The Markdown which the model writes itself, e.g., a note beside an entry; it follows the blocks.
    /// </summary>
    public string? Markdown { get; set; }
}