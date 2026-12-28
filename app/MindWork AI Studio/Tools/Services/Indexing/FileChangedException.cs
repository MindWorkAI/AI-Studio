namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// Thrown when a file changed while it was being read, so what was read of it belongs to no version of it.
/// </summary>
/// <remarks>
/// Nothing is wrong with the file: somebody saved it, or Git checked out another version of it. The next run
/// reads it again. The message is meant for the log, since the user reads one of their own.
/// </remarks>
/// <param name="filePath">The path of the file.</param>
public sealed class FileChangedException(string filePath) : IOException($"The file '{filePath}' changed while it was being read.")
{
    /// <summary>
    /// The path of the file.
    /// </summary>
    public string FilePath => filePath;
}