namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// The full text of a paper which a database handed out, or why there is none.
/// </summary>
internal sealed record PaperFullText
{
    private PaperFullText()
    {
    }

    /// <summary>
    /// The file with the text in the temporary folder, which belongs to the caller, or null when there is none.
    /// </summary>
    public string? FilePath { get; private init; }

    /// <summary>
    /// The extension which names the format of the file, with its dot.
    /// </summary>
    public string FileExtension { get; private init; } = string.Empty;

    /// <summary>
    /// The web address of the license, or null when the database did not say.
    /// </summary>
    public string? License { get; private init; }

    /// <summary>
    /// Why there is no file, or null when there is one.
    /// </summary>
    public FullTextMissingReason? MissingBecause { get; private init; }

    /// <summary>
    /// States a full text which lies in a file.
    /// </summary>
    /// <param name="filePath">The file.</param>
    /// <param name="fileExtension">The extension which names its format, with its dot.</param>
    /// <param name="license">The web address of the license, or null when the database did not say.</param>
    public static PaperFullText Of(string filePath, string fileExtension, string? license) => new() { FilePath = filePath, FileExtension = fileExtension, License = license };

    /// <summary>
    /// States that there is no full text.
    /// </summary>
    /// <param name="reason">Why there is none.</param>
    public static PaperFullText Missing(FullTextMissingReason reason) => new() { MissingBecause = reason };
}