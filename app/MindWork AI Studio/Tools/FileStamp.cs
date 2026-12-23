namespace AIStudio.Tools;

/// <summary>
/// The size and write time of a file, to notice that it changed.
/// </summary>
/// <param name="Length">The size of the file in bytes.</param>
/// <param name="LastWriteTimeUtc">When somebody wrote to the file last.</param>
internal readonly record struct FileStamp(long Length, DateTime LastWriteTimeUtc)
{
    /// <summary>
    /// Takes the stamp of a file as it is now.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>The stamp.</returns>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    public static FileStamp Read(string path)
    {
        var file = new FileInfo(path);
        file.Refresh();
        if (!file.Exists)
            throw new FileNotFoundException("The file does not exist.", path);

        return new(file.Length, file.LastWriteTimeUtc);
    }

    /// <summary>
    /// Whether a file still has this stamp.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>False when the file changed, is gone, or cannot be reached.</returns>
    public bool StillMatches(string path)
    {
        try
        {
            return Read(path) == this;
        }
        catch
        {
            return false;
        }
    }
}