using AIStudio.Tools.Security;
using AIStudio.Tools.Services;

namespace AIStudio.Tools.Web;

/// <summary>
/// Reads the text of a document downloaded from the web, through the runtime.
/// </summary>
/// <remarks>
/// The runtime reads PDFs, Word and OpenDocument texts, presentations, and spreadsheets. It
/// recognizes the format by the content, refuses programs whatever they are called, and filters
/// prompt injections while it streams the text. What it removed is reported with the action the
/// document is read for, naming the address of the document.
/// </remarks>
/// <param name="rustService">The runtime.</param>
/// <param name="logger">The logger.</param>
/// <param name="createPath">Makes up the path of a file for one document, or null for the temporary folder of AI Studio, see WebDocumentFiles. Tests pass a folder of their own.</param>
public sealed class WebDocumentReader(RustService rustService, ILogger<WebDocumentReader> logger, Func<string>? createPath = null)
{
    /// <summary>
    /// Makes up the path of a file for one document.
    /// </summary>
    /// <returns>The path, where no file exists yet.</returns>
    /// <exception cref="InvalidOperationException">AI Studio has not set its temporary folder yet.</exception>
    public string CreatePath() => (createPath ?? WebDocumentFiles.CreatePath)();

    /// <summary>
    /// Reads the text of a downloaded document.
    /// </summary>
    /// <param name="path">The file the document was downloaded to.</param>
    /// <param name="source">The address the document came from, as the user hears of it.</param>
    /// <param name="maxCharacters">How many characters of its text are kept at most.</param>
    /// <param name="reportingScope">The action the document is read for, or null to report what the filter removed right away.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The result of reading the document.</returns>
    public Task<FileExtractionResult> ReadAsync(string path, Uri source, int maxCharacters, PromptInjectionReportingScope? reportingScope, CancellationToken token) =>
        rustService.ReadArbitraryFileData(path, int.MaxValue, reportAs: PromptInjectionSource.WebContent(source.ToString()), reportingScope: reportingScope, token: token, maxCharacters: maxCharacters);

    /// <summary>
    /// Why the text of a document could not be read, as the model learns it.
    /// </summary>
    /// <remarks>
    /// English, like every other failure of reading the web, because it reaches the model. Only the
    /// code of the failure decides the text, never the message of the runtime: that one may name the
    /// path of the temporary file, such as when a virus scanner removed it before it was read, and
    /// with it the data directory and the user name of this computer. RustService logs the message.
    /// </remarks>
    /// <param name="extraction">The failed extraction.</param>
    internal static string DescribeFailure(FileExtractionResult extraction) => extraction.ErrorCode switch
    {
        FileExtractionErrorCode.UNSUPPORTED when extraction.DetectedFormat is not null => $"The document is a {extraction.DetectedFormat}, which AI Studio cannot read.",
        FileExtractionErrorCode.UNSUPPORTED => "The document has a format which AI Studio cannot read.",
        FileExtractionErrorCode.EXECUTABLE_REJECTED => "The address returned a program instead of a document, which is never read.",
        FileExtractionErrorCode.PACKAGE_TOO_LARGE => "The document would take up too much memory when unpacked, so its text cannot be read.",
        FileExtractionErrorCode.FILE_TOO_LARGE => "The document is too large to be read at once, so its text cannot be read.",
        FileExtractionErrorCode.PDF_ENCRYPTED => "The document is protected and cannot be opened.",
        FileExtractionErrorCode.NO_TEXT_EXTRACTED or FileExtractionErrorCode.NO_CONTENT => "No text could be read from the document. It might contain images only, such as a scanned PDF without a text layer.",
        FileExtractionErrorCode.NOT_A_VALID_PDF or FileExtractionErrorCode.NOT_A_VALID_SPREADSHEET or FileExtractionErrorCode.NOT_A_VALID_DOCUMENT or FileExtractionErrorCode.NOT_TEXT_CONTENT => "The document is damaged or not what it claims to be, so its text cannot be read.",
        FileExtractionErrorCode.TIMEOUT => "Reading the text of the document took too long.",
        _ => "AI Studio could not read the text of the document.",
    };

    /// <summary>
    /// Whether a failed extraction lies with the document itself, such as its format or a missing
    /// text layer, rather than with the runtime or the disk.
    /// </summary>
    /// <param name="errorCode">The code of the failed extraction.</param>
    internal static bool IsFailureOfTheDocument(FileExtractionErrorCode errorCode) => errorCode is
        FileExtractionErrorCode.UNSUPPORTED or FileExtractionErrorCode.EXECUTABLE_REJECTED or FileExtractionErrorCode.PACKAGE_TOO_LARGE or FileExtractionErrorCode.FILE_TOO_LARGE or FileExtractionErrorCode.PDF_ENCRYPTED or
        FileExtractionErrorCode.NO_TEXT_EXTRACTED or FileExtractionErrorCode.NO_CONTENT or
        FileExtractionErrorCode.NOT_A_VALID_PDF or FileExtractionErrorCode.NOT_A_VALID_SPREADSHEET or FileExtractionErrorCode.NOT_A_VALID_DOCUMENT or FileExtractionErrorCode.NOT_TEXT_CONTENT;

    /// <summary>
    /// Deletes the file of a document, should it exist.
    /// </summary>
    /// <param name="path">The path from CreatePath.</param>
    public void Delete(string path) => WebDocumentFiles.Delete(path, logger);
}