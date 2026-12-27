namespace AIStudio.Tools.FileReading;

/// <summary>
/// The outline of a file which the runtime made, see RustService.ReadFileOutlineAsync, or why it made none.
/// </summary>
/// <param name="Outline">The outline, or null when the runtime made none.</param>
/// <param name="FailureCode">Why the runtime made no outline, or NONE.</param>
/// <param name="FailureMessage">The technical description of the failure, meant for logs and diagnostics.</param>
/// <param name="DetectedFormat">The format the runtime identified by looking at the content, when it named one.</param>
public sealed record FileOutline(FileOutlineResponse? Outline, FileExtractionErrorCode FailureCode, string? FailureMessage, string? DetectedFormat)
{
    /// <summary>
    /// Gets a value indicating whether the runtime made the outline.
    /// </summary>
    public bool IsSuccess => this.Outline is not null && this.FailureCode is FileExtractionErrorCode.NONE;

    /// <summary>
    /// An outline which could not be made.
    /// </summary>
    /// <param name="code">Why the runtime made no outline.</param>
    /// <param name="message">The technical description of the failure.</param>
    /// <param name="detectedFormat">The format the runtime identified, if it named one.</param>
    public static FileOutline Failed(FileExtractionErrorCode code, string? message, string? detectedFormat = null) => new(null, code, message, detectedFormat);
}