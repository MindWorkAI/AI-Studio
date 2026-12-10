namespace AIStudio.Chat;

/// <summary>
/// A document which the AI loaded from the web while it answered, such as a PDF, kept whole by its chat.
/// </summary>
/// <remarks>
/// The document is attached to the question the answer belongs to. Its text, read and filtered once, lies in the
/// provenance store, see FileAttachment.ProvenanceId, so every later request of the chat sends it without loading
/// or reading the document again. The file stays with the chat, so that the user can look at what the AI read.
/// </remarks>
/// <param name="FileName">The name of the file, which AI Studio made from the title of the document.</param>
/// <param name="FilePath">The path of the file, staged or in the folder of its chat.</param>
/// <param name="FileSizeBytes">The size of the file in bytes.</param>
/// <param name="SourceAddress">The address the AI asked for, before any redirect, see ChatThread.FindLoadedWebDocument.</param>
/// <param name="Title">The title of the document, after the prompt injection filter.</param>
/// <param name="IsStaged">Whether the file still waits in the temporary folder of AI Studio for its chat to be stored.</param>
public sealed record ManagedWebDocumentAttachment(string FileName, string FilePath, long FileSizeBytes, string SourceAddress, string Title, bool IsStaged)
    : ManagedAttachment(FileName, FilePath, FileSizeBytes)
{
    /// <summary>The folder within the attachments folder which holds the documents the AI loaded from the web.</summary>
    internal const string WEB_DOCUMENTS_FOLDER = "web-documents";

    /// <inheritdoc />
    protected override string KindFolder => WEB_DOCUMENTS_FOLDER;

    /// <summary>Gets the directory which holds the documents the AI loaded from the web for a chat.</summary>
    /// <param name="chatDirectory">The directory of the chat.</param>
    /// <returns>The directory, which may not exist yet.</returns>
    public static string GetWebDocumentDirectory(string chatDirectory) => GetDirectory(chatDirectory, WEB_DOCUMENTS_FOLDER);

    /// <summary>Refreshes the path-derived name and current file size.</summary>
    /// <remarks>
    /// Keeps the kind: rebuilt from its path, the document would become an ordinary attachment, and nobody would
    /// delete its file anymore.
    /// </remarks>
    public override ManagedAttachment Normalize()
    {
        var size = File.Exists(this.FilePath) ? new FileInfo(this.FilePath).Length : 0;
        return this with { FileName = Path.GetFileName(this.FilePath), FileSizeBytes = size };
    }

    /// <inheritdoc />
    public override ManagedAttachment WithFilePath(string filePath) => new ManagedWebDocumentAttachment(this.FileName, filePath, this.FileSizeBytes, this.SourceAddress, this.Title, this.IsStaged) { ProvenanceId = this.ProvenanceId, Version = this.Version };

    /// <summary>
    /// Moves a downloaded document into a folder of its own in the temporary folder of AI Studio, see TemporaryFiles.
    /// </summary>
    /// <remarks>
    /// The file is named after the title, so that the user recognizes it while the chat is not stored yet; storing the
    /// chat numbers it, see WorkspaceBehaviour.FinalizeStagedAttachments. Moved rather than copied: the download lies in
    /// the temporary folder already.
    /// </remarks>
    /// <param name="downloadedPath">The file the document was downloaded to, which this takes over.</param>
    /// <param name="extension">The extension of the document, with its leading period.</param>
    /// <param name="sourceAddress">The address the AI asked for.</param>
    /// <param name="title">The title of the document, after the prompt injection filter.</param>
    /// <returns>The staged document.</returns>
    public static ManagedWebDocumentAttachment CreateStaged(string downloadedPath, string extension, string sourceAddress, string title)
    {
        var operationDirectory = TemporaryFiles.CreateDirectory();
        try
        {
            var stagingPath = Path.Combine(operationDirectory, $"{NormalizeTitleStem(title, extension)}{extension}");
            File.Move(downloadedPath, stagingPath);
            return new(Path.GetFileName(stagingPath), stagingPath, new FileInfo(stagingPath).Length, sourceAddress, title, IsStaged: true);
        }
        catch
        {
            Directory.Delete(operationDirectory, recursive: true);
            throw;
        }
    }

    /// <summary>Normalizes the title of a document for the name of its file.</summary>
    /// <remarks>
    /// The title of a document is often its file name, such as report.pdf, whose extension would otherwise appear twice.
    /// </remarks>
    /// <param name="title">The title of the document.</param>
    /// <param name="extension">The extension of the file, with its leading period, which the title loses where it ends with it.</param>
    /// <returns>A non-empty stem containing at most 80 Unicode text characters.</returns>
    internal static string NormalizeTitleStem(string title, string extension)
    {
        var stem = extension.Length > 0 && title.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ? title[..^extension.Length] : title;
        return NormalizeStem(stem, "document");
    }
}