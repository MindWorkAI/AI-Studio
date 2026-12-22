namespace AIStudio.Tools;

/// <summary>
/// Lets go of the files in a folder which nobody used for a while.
/// </summary>
/// <remarks>
/// For what AI Studio keeps to save work it can do again, e.g., the descriptions of images. The time of the last use is
/// the modification time of a file, so nothing has to open the files to tell their age, and a backup carries the time
/// along, as a restore sets it again.
/// </remarks>
internal static class UnusedFiles
{
    /// <summary>
    /// Notes that somebody used a file, so that it stays for another while.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="now">The current time.</param>
    /// <param name="logger">The logger.</param>
    public static void MarkAsUsed(string path, DateTimeOffset now, ILogger logger)
    {
        try
        {
            File.SetLastWriteTimeUtc(path, now.UtcDateTime);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The file goes earlier than it should, and AI Studio does the work again; nothing else is lost:
            logger.LogWarning(exception, "The time of the last use of a file cannot be noted.");
        }
    }

    /// <summary>
    /// Removes the files of a folder which nobody used for a while, along with what a crash left behind there.
    /// </summary>
    /// <remarks>
    /// Call it only for a folder which belongs to AI Studio alone. Its subfolders stay untouched.
    /// </remarks>
    /// <param name="folder">The folder; it does not have to exist.</param>
    /// <param name="keepFor">How long a file stays after its last use.</param>
    /// <param name="now">The current time.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>How many files went.</returns>
    public static int Remove(string folder, TimeSpan keepFor, DateTimeOffset now, ILogger logger, CancellationToken token)
    {
        if (!Directory.Exists(folder))
            return 0;

        var removed = 0;
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles())
        {
            token.ThrowIfCancellationRequested();
            if (now.UtcDateTime - file.LastWriteTimeUtc <= keepFor)
                continue;

            try
            {
                file.Delete();
                removed++;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(exception, "A file which nobody used for a while cannot be removed.");
            }
        }

        return removed;
    }
}