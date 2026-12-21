namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// Thrown when a file vanished from the disk while it was being read, cf. VanishedFileCheck.
/// </summary>
/// <remarks>
/// No failure of the file: it was renamed, moved, or deleted meanwhile. The message is meant for
/// the log, since the user never sees it.
/// </remarks>
/// <param name="filePath">The path the file had.</param>
public sealed class FileVanishedException(string filePath) : IOException($"The file '{filePath}' vanished while it was being read.")
{
    /// <summary>
    /// The path the file had.
    /// </summary>
    public string FilePath => filePath;
}