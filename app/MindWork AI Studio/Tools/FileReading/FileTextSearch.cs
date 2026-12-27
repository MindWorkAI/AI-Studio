namespace AIStudio.Tools.FileReading;

/// <summary>
/// A search of a file which the runtime ran, see RustService.SearchFileAsync, or why it ran none.
/// </summary>
/// <param name="Response">What the search found, or null when the runtime did not search the file.</param>
/// <param name="FailureCode">Why the runtime did not search the file, or NONE.</param>
/// <param name="FailureMessage">The technical description of the failure, meant for logs and diagnostics.</param>
/// <param name="Unit">What the units of the file count, when the part starts behind the end of the file.</param>
/// <param name="LastUnit">The last unit of the file, when the part starts behind it.</param>
public sealed record FileTextSearch(FileTextSearchResponse? Response, FileExtractionErrorCode FailureCode, string? FailureMessage, FileReadUnit? Unit = null, int? LastUnit = null)
{
    /// <summary>
    /// Gets a value indicating whether the runtime searched the file.
    /// </summary>
    public bool IsSuccess => this.Response is not null && this.FailureCode is FileExtractionErrorCode.NONE;

    /// <summary>
    /// A search which could not run.
    /// </summary>
    /// <param name="code">Why the runtime did not search the file.</param>
    /// <param name="message">The technical description of the failure.</param>
    /// <param name="unit">What the units of the file count, when the part starts behind the end of the file.</param>
    /// <param name="lastUnit">The last unit of the file, when the part starts behind it.</param>
    public static FileTextSearch Failed(FileExtractionErrorCode code, string? message, FileReadUnit? unit = null, int? lastUnit = null) => new(null, code, message, unit, lastUnit);
}