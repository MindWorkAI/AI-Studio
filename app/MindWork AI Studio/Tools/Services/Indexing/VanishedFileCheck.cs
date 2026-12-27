namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// Notices that a file vanished from the disk while it is being read, e.g., since the user renamed it.
/// </summary>
/// <remarks>
/// Embedding a large file takes up to an hour with a local model. A file renamed meanwhile would
/// otherwise be embedded to its end, under a name which no longer exists, and then removed again,
/// since its path is gone. The file is checked between its chunks, as often as once per INTERVAL:
/// often enough to stop within one batch, seldom enough to cost nothing next to embedding.
/// </remarks>
/// <param name="filePath">The file the user sees, for an audio or video file not its transcript.</param>
/// <param name="timeProvider">The clock, passed in so the interval can be tested.</param>
internal sealed class VanishedFileCheck(string filePath, TimeProvider timeProvider)
{
    /// <summary>
    /// How long a check holds, before the next one looks at the disk again.
    /// </summary>
    public static readonly TimeSpan INTERVAL = TimeSpan.FromSeconds(1);

    private DateTimeOffset? lastCheckUtc;

    /// <summary>
    /// Throws when the file is gone, unless the last check was less than INTERVAL ago.
    /// </summary>
    /// <exception cref="FileVanishedException">The file is gone.</exception>
    public void ThrowIfVanished()
    {
        var nowUtc = timeProvider.GetUtcNow();
        if (this.lastCheckUtc is { } previousCheckUtc && nowUtc - previousCheckUtc < INTERVAL)
            return;

        this.lastCheckUtc = nowUtc;
        ThrowIfGone(filePath);
    }

    /// <summary>
    /// Throws when a file is gone, whenever asked.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <exception cref="FileVanishedException">The file is gone.</exception>
    public static void ThrowIfGone(string path)
    {
        if (!File.Exists(path))
            throw new FileVanishedException(path);
    }
}