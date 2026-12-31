namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// What the cache notes about a paper, in a file next to those with its full text.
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
    /// Whether the database has the paper only as a document, such as a PDF file. Nobody then asks for its web version again.
    /// </summary>
    public bool HasNoWebVersion { get; set; }
}