namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// A paper which a tool may read, see PaperLibrary.
/// </summary>
/// <param name="Publication">What its database says about it, unfiltered.</param>
/// <param name="License">The web address of its license, or null when the database did not say.</param>
/// <param name="FilePath">The file with the full text, whose extension names the format, or null when there is none.</param>
/// <param name="MissingBecause">Why there is no full text, or null when there is one.</param>
internal sealed record LoadedPaper(Publication Publication, string? License, string? FilePath, FullTextMissingReason? MissingBecause)
{
    /// <summary>
    /// Whether there may be a newer version than this one: the latest was wanted, but the database did not answer.
    /// </summary>
    public bool MayBeOutdated { get; init; }
}