using AIStudio.Tools.FileReading;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

/// <summary>
/// Tells the model why the runtime could not read a file.
/// </summary>
internal static class FilePartFailures
{
    /// <summary>
    /// Why a part could not be read, for the model.
    /// </summary>
    /// <remarks>
    /// A range behind the end of the file names the last unit there is, where the runtime knows it.
    /// </remarks>
    /// <param name="part">The part which failed.</param>
    public static Exception FailureOf(FilePart part) => part is { FailureCode: FileExtractionErrorCode.RANGE_OUT_OF_BOUNDS, End.LastUnit: { } lastUnit }
        ? new ArgumentException($"Argument '{FilePartArguments.FROM_ARGUMENT}' lies behind the end of the file, whose last {FileUnitNames.UnitNameOf(part.Facts?.Unit)} is {lastUnit}.")
        : FailureOf(part.FailureCode, part.FailureMessage);

    /// <summary>
    /// Why a file could not be searched, for the model.
    /// </summary>
    /// <remarks>
    /// A range behind the end of the file names the last unit there is, as for a part to read.
    /// </remarks>
    /// <param name="search">The search which failed.</param>
    public static Exception FailureOf(FileTextSearch search) => search is { FailureCode: FileExtractionErrorCode.RANGE_OUT_OF_BOUNDS, LastUnit: { } lastUnit }
        ? new ArgumentException($"Argument '{FilePartArguments.FROM_ARGUMENT}' lies behind the end of the file, whose last {FileUnitNames.UnitNameOf(search.Unit)} is {lastUnit}.")
        : FailureOf(search.FailureCode, search.FailureMessage);

    /// <summary>
    /// Why a file could not be read, for the model.
    /// </summary>
    /// <remarks>
    /// A failure which the arguments caused, such as a range behind the end of the file, becomes an ArgumentException,
    /// whose text names what would have worked. A failure of the file, such as a damaged one, says what is wrong with it.
    /// The texts of the runtime go to the model only where they concern the arguments; the others may name the full path.
    /// </remarks>
    /// <param name="code">Why the runtime could not read the file.</param>
    /// <param name="message">The text of the runtime.</param>
    public static Exception FailureOf(FileExtractionErrorCode code, string? message) => code switch
    {
        FileExtractionErrorCode.CANCELLED => new OperationCanceledException(),
        FileExtractionErrorCode.RANGE_OUT_OF_BOUNDS or FileExtractionErrorCode.RANGE_NOT_SUPPORTED or FileExtractionErrorCode.SHEET_NOT_FOUND or FileExtractionErrorCode.INVALID_REQUEST => new ArgumentException(message ?? "The arguments do not fit this file."),
        FileExtractionErrorCode.PDF_ENCRYPTED => new FileUnreadableException("The file is protected by a password, so it cannot be read."),
        FileExtractionErrorCode.NOT_A_VALID_PDF or FileExtractionErrorCode.NOT_A_VALID_SPREADSHEET or FileExtractionErrorCode.NOT_A_VALID_DOCUMENT or FileExtractionErrorCode.FORMAT_DETECTION_FAILED or FileExtractionErrorCode.EXTENSION_MISMATCH => new FileUnreadableException("The file is damaged, or its content does not match its type, so it cannot be read."),
        FileExtractionErrorCode.EXECUTABLE_REJECTED => new FileUnreadableException("The file is a program, which the tool does not read."),
        FileExtractionErrorCode.UNSUPPORTED or FileExtractionErrorCode.NOT_TEXT_CONTENT => new FileUnreadableException("The tool cannot read files of this kind as text."),
        FileExtractionErrorCode.FILE_TOO_LARGE or FileExtractionErrorCode.PACKAGE_TOO_LARGE => new FileUnreadableException("The file is too large to be read."),
        FileExtractionErrorCode.FILE_LOCKED => new FileUnreadableException("Another program locks the file, so it cannot be read right now."),
        FileExtractionErrorCode.FILE_NOT_FOUND => new FileUnreadableException("The file was gone by the time it was to be read."),
        FileExtractionErrorCode.FILE_NOT_READABLE => new FileUnreadableException("The file cannot be read, e.g., for lack of permission."),
        FileExtractionErrorCode.NO_TEXT_EXTRACTED or FileExtractionErrorCode.NO_CONTENT or FileExtractionErrorCode.PAGE_EXTRACTION_FAILED => new FileUnreadableException("The file holds no text which the tool can read, e.g., because its pages are scanned images."),
        FileExtractionErrorCode.PDFIUM_UNAVAILABLE or FileExtractionErrorCode.PANDOC_UNAVAILABLE => new FileUnreadableException("A component which reading files of this kind needs is missing on this computer."),
        FileExtractionErrorCode.TIMEOUT => new FileUnreadableException("Reading the file took too long."),
        _ => new FileUnreadableException("The file could not be read.")
    };
}