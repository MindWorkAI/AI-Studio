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
/// <param name="SourceAddress">The address the document was loaded from.</param>
/// <param name="Title">The title of the document, after the prompt injection filter.</param>
/// <param name="IsStaged">Whether the file still waits in the temporary folder of AI Studio for its chat to be stored.</param>
public sealed record ManagedWebDocumentAttachment(string FileName, string FilePath, long FileSizeBytes, string SourceAddress, string Title, bool IsStaged)
    : ManagedAttachment(FileName, FilePath, FileSizeBytes)
{
    /// <summary>The folder within the attachments folder which holds the documents the AI loaded from the web.</summary>
    private const string WEB_DOCUMENTS_FOLDER = "web-documents";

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

    /// <summary>Normalizes the title of a document for the name of its file.</summary>
    /// <param name="title">The title of the document.</param>
    /// <returns>A non-empty stem containing at most 80 Unicode text characters.</returns>
    internal static string NormalizeTitleStem(string title) => NormalizeStem(title, "document");
}