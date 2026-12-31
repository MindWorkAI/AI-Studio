namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// What the cache notes about a paper, in a file next to the one with its full text.
/// </summary>
internal sealed record StoredPaper
{
    /// <summary>
    /// What the database says about the paper, unfiltered.
    /// </summary>
    public Publication? Publication { get; set; }

    /// <summary>
    /// The web address of the license, or null when the database does not say.
    /// </summary>
    public string? License { get; set; }

    /// <summary>
    /// The extension of the file with the full text, including the leading dot, e.g., <c>.pdf</c>.
    /// </summary>
    public string FileExtension { get; set; } = string.Empty;
}