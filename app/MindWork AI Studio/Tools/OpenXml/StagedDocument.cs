using AIStudio.Settings;

namespace AIStudio.Tools.OpenXml;

/// <summary>
/// A file below the data directory, in which a new Office document or a piece of it comes about, such as the skeleton
/// of a document or a picture for it, before the document goes into the file the user chose, see TargetFile.
/// </summary>
/// <remarks>
/// <para>
/// The folder lies below the data directory rather than in the temporary folder of the system: on many Linux
/// systems, the temporary folder lives in memory (tmpfs), and a document with videos takes hundreds of megabytes.
/// A backup leaves the folder out, see DataBackupContents.
/// </para>
/// <para>
/// Disposing the file removes it. A file left behind, e.g., after a crash, is removed by the next document which
/// comes about here, once it is a day old. Tests, which have no data directory, use the temporary folder.
/// </para>
/// </remarks>
internal sealed class StagedDocument : IDisposable
{
    /// <summary>
    /// The folder below the data directory, see DataBackupContents.
    /// </summary>
    public const string DIRECTORY = ".document-staging/";

    private static readonly TimeSpan AGE_OF_LEFTOVERS = TimeSpan.FromDays(1);

    private readonly ILogger logger;

    private StagedDocument(string filePath, ILogger logger)
    {
        this.FilePath = filePath;
        this.logger = logger;
    }

    /// <summary>
    /// The path of the file, which does not exist until the document is written into it.
    /// </summary>
    public string FilePath { get; }

    /// <summary>
    /// Reserves a file for a new document and removes what earlier documents left behind.
    /// </summary>
    /// <param name="fileExtension">The extension of the document, including the leading dot.</param>
    /// <param name="logger">Where to report a file which cannot be removed.</param>
    /// <returns>The file, which does not exist yet.</returns>
    public static StagedDocument Create(string fileExtension, ILogger logger)
    {
        var directory = Path.Join(SettingsManager.DataDirectory ?? Path.GetTempPath(), DIRECTORY);
        Directory.CreateDirectory(directory);
        RemoveLeftovers(directory, logger);

        return new StagedDocument(Path.Join(directory, $"{Guid.NewGuid():N}{fileExtension}"), logger);
    }

    /// <summary>
    /// Streams the complete document into the file the user chose, see TargetFile.WriteOverAsync.
    /// </summary>
    /// <param name="targetPath">The path of the file the user chose.</param>
    /// <param name="token">The cancellation token.</param>
    public Task WriteIntoAsync(string targetPath, CancellationToken token) => TargetFile.WriteOverAsync(this.FilePath, targetPath, this.logger, token);

    /// <summary>
    /// Removes the file.
    /// </summary>
    public void Dispose() => TargetFile.DeleteQuietly(this.FilePath, this.logger);

    /// <summary>
    /// Removes the files which are older than a day, e.g., after a crash.
    /// </summary>
    private static void RemoveLeftovers(string directory, ILogger logger)
    {
        var oldest = DateTime.UtcNow - AGE_OF_LEFTOVERS;
        foreach (var file in new DirectoryInfo(directory).EnumerateFiles())
        {
            if (file.LastWriteTimeUtc < oldest)
                TargetFile.DeleteQuietly(file.FullName, logger);
        }
    }
}