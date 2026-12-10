using AIStudio.Tools.Rust;

namespace AIStudio.Tools.Web;

/// <summary>
/// Decides from a response's media type whether AI Studio can read it, and how.
/// </summary>
/// <remarks>
/// Pages and text formats are read here, documents such as PDFs through the runtime. Both the
/// retrieval of a page and the links to documents which a page embeds ask here what a document is,
/// so that one list decides for both.
/// </remarks>
internal static class WebContentTypeClassifier
{
    private static readonly HashSet<string> HTML_MEDIA_TYPES = new(StringComparer.OrdinalIgnoreCase)
    {
        "text/html", "application/xhtml+xml",
    };

    /// <summary>
    /// The text formats outside of text/* which are worth reading. JSON and XML are covered by
    /// their suffixes as well, so problem+json or rss+xml need no entry of their own.
    /// </summary>
    private static readonly HashSet<string> APPLICATION_TEXT_MEDIA_TYPES = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/json", "application/xml", "application/x-ndjson", "application/javascript", "application/x-javascript",
        "application/yaml", "application/x-yaml", "application/toml", "application/sql",
    };

    /// <summary>
    /// The media types which declare a document the runtime reads, such as a PDF, with the extension of their files.
    /// </summary>
    private static readonly Dictionary<string, string> DOCUMENT_MEDIA_TYPES = new(StringComparer.OrdinalIgnoreCase)
    {
        ["application/pdf"] = ".pdf",
        ["application/vnd.openxmlformats-officedocument.wordprocessingml.document"] = ".docx",
        ["application/vnd.openxmlformats-officedocument.presentationml.presentation"] = ".pptx",
        ["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"] = ".xlsx",
        ["application/vnd.oasis.opendocument.text"] = ".odt",
        ["application/vnd.oasis.opendocument.presentation"] = ".odp",
        ["application/vnd.oasis.opendocument.spreadsheet"] = ".ods",
        ["application/vnd.ms-excel"] = ".xls",
    };

    /// <summary>
    /// The media types of archives, programs, and installers, which declare themselves as no document.
    /// </summary>
    private static readonly HashSet<string> NO_DOCUMENT_MEDIA_TYPES = new(StringComparer.OrdinalIgnoreCase)
    {
        // Archives:
        "application/zip", "application/x-zip-compressed", "application/x-7z-compressed", "application/x-rar-compressed",
        "application/vnd.rar", "application/gzip", "application/x-gzip", "application/x-tar", "application/x-bzip2",
        "application/x-xz", "application/zstd", "application/x-iso9660-image", "application/x-apple-diskimage",

        // Programs and installers:
        "application/x-msdownload", "application/x-msdos-program", "application/vnd.microsoft.portable-executable",
        "application/x-executable", "application/x-elf", "application/x-mach-binary", "application/x-msi",
        "application/x-ms-installer", "application/vnd.android.package-archive", "application/java-archive",
        "application/x-sh", "application/wasm",
    };

    /// <summary>
    /// The file types the runtime reads as documents. Images are none: a model could not take
    /// arbitrarily many of them anyway.
    /// </summary>
    private static readonly FileTypeFilter[] DOCUMENT_FILE_TYPES = [FileTypes.PDF, FileTypes.WORD, FileTypes.SPREADSHEET, FileTypes.POWER_POINT];

    /// <summary>
    /// Classifies a media type, such as text/html or application/json.
    /// </summary>
    /// <remarks>
    /// A missing media type counts as HTML, as it always did: servers leaving it out are
    /// almost always serving a page.<br/><br/>
    /// Binary formats are not read as text, even those holding text, such as PDF: their bytes
    /// decoded as text are noise, and what a model would make of them is worse than nothing. The
    /// runtime reads the text of a document instead, where the caller allows it, see
    /// IsDocumentCandidate. The suffix rules apply to application/* only, which keeps
    /// image/svg+xml out.
    /// </remarks>
    /// <param name="mediaType">The media type without its parameters.</param>
    /// <returns>How the content is read, or null when it cannot be read as a page or as text.</returns>
    public static WebContentKind? Classify(string mediaType)
    {
        mediaType = mediaType.Trim();
        if (mediaType.Length is 0 || HTML_MEDIA_TYPES.Contains(mediaType))
            return WebContentKind.HTML_PAGE;

        if (mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase) || APPLICATION_TEXT_MEDIA_TYPES.Contains(mediaType) || HasTextSuffix(mediaType))
            return WebContentKind.TEXT_DOCUMENT;

        return null;
    }

    /// <summary>
    /// Whether a response of this media type may hold a document such as a PDF.
    /// </summary>
    /// <remarks>
    /// Documents arrive as application/*, often as application/octet-stream, and sometimes without
    /// any media type. The runtime decides by the content which of them it reads. An image, a
    /// recording, or a video is none, and neither is an archive, a program, or an installer which
    /// declares itself as one: downloading it first would cost up to the size limit of documents
    /// before the runtime refused it. Such a response is refused as an unsupported content type
    /// before its body is downloaded, unless the file name of its address names a document, since a
    /// server may send a Word or OpenDocument file, an archive inside, as application/zip. A response
    /// without a media type is read as HTML, unless the file name of its address names a document.
    /// </remarks>
    /// <param name="mediaType">The media type of the response, or an empty one when it has none.</param>
    /// <param name="finalUrl">The address which returned it, after every redirect.</param>
    public static bool IsDocumentCandidate(string mediaType, Uri finalUrl)
    {
        mediaType = mediaType.Trim();
        if (mediaType.Length is 0 || NO_DOCUMENT_MEDIA_TYPES.Contains(mediaType))
            return NamesDocument(finalUrl.AbsolutePath);

        return Classify(mediaType) is null && mediaType.StartsWith("application/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Whether a media type declares a document the runtime reads, such as application/pdf.
    /// </summary>
    /// <param name="mediaType">The media type without its parameters.</param>
    public static bool IsDocumentMediaType(string mediaType) => DOCUMENT_MEDIA_TYPES.ContainsKey(mediaType.Trim());

    /// <summary>
    /// The extension of the file a document is kept in, such as .pdf.
    /// </summary>
    /// <remarks>
    /// Taken from the file name the server gave the document, else from the file name of its address, else from its
    /// media type, each only when it names a document, see NamesDocument. The runtime read the document by its content,
    /// so the extension may name another kind of document than the content is; a chat which keeps the document needs
    /// one all the same, since it tells documents from other files by their extension.
    /// </remarks>
    /// <param name="fileName">The file name the server gave the document in its Content-Disposition header, if any.</param>
    /// <param name="finalUrl">The address which returned the document, after every redirect.</param>
    /// <param name="mediaType">The media type of the response, with or without its parameters.</param>
    /// <returns>The extension in lowercase with its leading period, or null when nothing names a document.</returns>
    public static string? FindDocumentExtension(string? fileName, Uri finalUrl, string mediaType)
    {
        if (!string.IsNullOrWhiteSpace(fileName) && NamesDocument(fileName))
            return Path.GetExtension(Uri.UnescapeDataString(fileName)).ToLowerInvariant();

        if (NamesDocument(finalUrl.AbsolutePath))
            return Path.GetExtension(Uri.UnescapeDataString(finalUrl.AbsolutePath)).ToLowerInvariant();

        return DOCUMENT_MEDIA_TYPES.GetValueOrDefault(mediaType.Split(';', 2)[0].Trim());
    }

    /// <summary>
    /// Whether the file name of an address path has the extension of a document, such as .pdf.
    /// </summary>
    /// <remarks>
    /// The extensions are those of FileTypes, which the attachments of the chat accept as well.
    /// </remarks>
    /// <param name="path">The path of an address, escaped or not.</param>
    public static bool NamesDocument(string path) => FileTypes.IsAllowedExtension(Path.GetExtension(Uri.UnescapeDataString(path)), DOCUMENT_FILE_TYPES);

    /// <summary>
    /// Whether an application/* type states that it is JSON or XML, such as problem+json.
    /// </summary>
    private static bool HasTextSuffix(string mediaType) =>
        mediaType.StartsWith("application/", StringComparison.OrdinalIgnoreCase) &&
        (mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase) || mediaType.EndsWith("+xml", StringComparison.OrdinalIgnoreCase));
}