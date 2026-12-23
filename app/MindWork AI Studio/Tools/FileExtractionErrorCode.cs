namespace AIStudio.Tools;

/// <summary>
/// Why reading a file failed. The Rust runtime reports these codes as part of the content
/// stream, so the app can tell the user what happened instead of showing an empty document.
/// </summary>
public enum FileExtractionErrorCode
{
    /// <summary>
    /// No failure happened.
    /// </summary>
    NONE,

    /// <summary>
    /// A code this version does not know, e.g. from a newer runtime.
    /// </summary>
    UNKNOWN,

    //
    // Codes reported by the Rust runtime:
    //

    INVALID_REQUEST,
    FILE_NOT_FOUND,
    FILE_NOT_READABLE,

    /// <summary>
    /// Another program holds the file open and denies reading it.
    /// </summary>
    FILE_LOCKED,

    FORMAT_DETECTION_FAILED,
    NOT_A_VALID_PDF,
    NOT_A_VALID_SPREADSHEET,

    /// <summary>
    /// The package of a Word, OpenDocument, or presentation file is broken, e.g. a damaged
    /// archive or a missing part inside it.
    /// </summary>
    NOT_A_VALID_DOCUMENT,

    PDFIUM_UNAVAILABLE,
    PDF_ENCRYPTED,
    PAGE_EXTRACTION_FAILED,
    NO_TEXT_EXTRACTED,

    /// <summary>
    /// The content does not match the file extension. This is a notice, not a failure: the file
    /// was read according to its content.
    /// </summary>
    EXTENSION_MISMATCH,

    /// <summary>
    /// The runtime stopped reading at the character limit of the app, and the file holds more content. This is a
    /// notice, not a failure: the content up to the limit is complete.
    /// </summary>
    CONTENT_SHORTENED,

    /// <summary>
    /// The file was read as text, but its bytes are not text.
    /// </summary>
    NOT_TEXT_CONTENT,

    /// <summary>
    /// The file is a program, an installer, or an app package, no matter what its extension claims.
    /// </summary>
    EXECUTABLE_REJECTED,

    /// <summary>
    /// The package of an Office document has too many parts, or would take up too much memory when
    /// unpacked.
    /// </summary>
    PACKAGE_TOO_LARGE,

    /// <summary>
    /// The file is too large for a reader which holds it in memory whole, such as Pandoc for an HTML file.
    /// </summary>
    FILE_TOO_LARGE,

    /// <summary>
    /// The app asked for a part of a file which its format cannot answer, e.g. for a range of lines of a format without
    /// lines, or for a sheet of a file which is no workbook.
    /// </summary>
    RANGE_NOT_SUPPORTED,

    /// <summary>
    /// The part of the file starts behind its end. The end of the part tells where the file ends.
    /// </summary>
    RANGE_OUT_OF_BOUNDS,

    /// <summary>
    /// The workbook has no sheet of the name the app asked for.
    /// </summary>
    SHEET_NOT_FOUND,

    UNSUPPORTED,
    INTERNAL,

    //
    // Codes reported by the app itself:
    //

    /// <summary>
    /// Reading the file needs Pandoc, which is not available.
    /// </summary>
    PANDOC_UNAVAILABLE,

    /// <summary>
    /// The runtime answered with an unsuccessful HTTP status.
    /// </summary>
    REQUEST_FAILED,

    /// <summary>
    /// Reading the file took longer than the app is willing to wait.
    /// </summary>
    TIMEOUT,

    /// <summary>
    /// The runtime sent something the app could not deserialize.
    /// </summary>
    INVALID_RESPONSE,

    /// <summary>
    /// The extraction finished without reporting a failure, but produced no content at all.
    /// </summary>
    NO_CONTENT,

    /// <summary>
    /// A selected audio or video file could not be prepared for transcription for a reason which
    /// lies in the file itself, such as a damaged container or an unsupported audio codec.
    /// </summary>
    MEDIA_PROCESSING_FAILED,

    /// <summary>
    /// The caller no longer needs the content, e.g. because the user closed the dialog which
    /// asked for it. This is not a failure: nobody has to be told about it, which is why there
    /// is no user-facing message for this code.
    /// </summary>
    CANCELLED,
}