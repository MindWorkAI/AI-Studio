using AIStudio.Tools.FileSearch;

namespace AIStudio.Tools.FileWriting;

/// <summary>
/// A file as it is at one moment, to find out later whether somebody changed it since.
/// </summary>
/// <remarks>
/// The size and the time of the last change stand for the content, as in WrittenFile: reading a whole file only to compare
/// it would take too long for a large one.
/// </remarks>
/// <param name="PhysicalPath">The full path with every link along it resolved, so that each way to the file leads to the same path.</param>
/// <param name="SizeBytes">How large the file is.</param>
/// <param name="LastWriteUtc">When the file was changed last.</param>
public sealed record FileState(string PhysicalPath, long SizeBytes, DateTime LastWriteUtc)
{
    /// <summary>
    /// How the names of files compare. Except on Linux, a file is usually found whatever the case of its name.
    /// </summary>
    private static readonly StringComparison NAME_COMPARISON = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    /// <summary>
    /// Looks at a file.
    /// </summary>
    /// <param name="path">The full path of the file, which may lead through links.</param>
    /// <returns>The file as it is now, or null when there is none or nobody may look at it.</returns>
    public static FileState? Read(string path)
    {
        try
        {
            var file = new FileInfo(PathTools.ResolveLinks(path));
            return file.Exists ? new(file.FullName, file.Length, file.LastWriteTimeUtc) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether this is the same file, and nobody changed it between the two moments.
    /// </summary>
    /// <remarks>
    /// The model may write the same name once in another case or with decomposed letters, and macOS finds the file either
    /// way.
    /// </remarks>
    /// <param name="other">The file at the other moment.</param>
    public bool IsUnchangedFrom(FileState other) =>
        this.SizeBytes == other.SizeBytes
        && this.LastWriteUtc == other.LastWriteUtc
        && string.Equals(FileSearchRoots.Compose(this.PhysicalPath), FileSearchRoots.Compose(other.PhysicalPath), NAME_COMPARISON);
}