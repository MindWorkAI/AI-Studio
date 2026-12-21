namespace AIStudio.Tools.OpenXml;

/// <summary>
/// A file in the temporary folder of AI Studio, in which a new Office document or a piece of it comes about, such as
/// the skeleton of a document or a picture for it, before the document goes into the file the user chose, see
/// TargetFile.
/// </summary>
/// <remarks>
/// <para>
/// The temporary folder of AI Studio lies below the data directory rather than in the temporary folder of the system:
/// on many Linux systems, the temporary folder lives in memory (tmpfs), and a document with videos takes hundreds of
/// megabytes, see TemporaryFiles.
/// </para>
/// <para>
/// Disposing the file removes it. A file left behind, e.g., after a crash, is gone with the next start of AI Studio.
/// </para>
/// </remarks>
internal sealed class StagedDocument : IDisposable
{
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
    /// Reserves a file for a new document.
    /// </summary>
    /// <param name="fileExtension">The extension of the document, including the leading dot.</param>
    /// <param name="logger">Where to report a file which cannot be removed.</param>
    /// <returns>The file, which does not exist yet.</returns>
    public static StagedDocument Create(string fileExtension, ILogger logger) => new(TemporaryFiles.GetFilePath(fileExtension), logger);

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
}