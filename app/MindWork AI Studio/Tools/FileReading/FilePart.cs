using AIStudio.Tools.Security;

namespace AIStudio.Tools.FileReading;

/// <summary>
/// A part of a file which the runtime read, such as the pages 10 to 12 of a PDF, together with what it knows about the
/// file and where the part goes on.
/// </summary>
/// <remarks>
/// Facts and End stay set when reading failed, as far as the runtime sent them: a part behind the end of a file fails
/// with RANGE_OUT_OF_BOUNDS, and its end names the last unit of the file. The segments of a failed part stay empty, so
/// that nothing of it reaches the AI as if it were the content of the file.
/// </remarks>
public sealed record FilePart
{
    /// <summary>
    /// What the runtime knows about the file, or null when it failed before it told.
    /// </summary>
    public FileFacts? Facts { get; init; }

    /// <summary>
    /// The content of the part, one segment per unit, in order. With FilePartRequest.WithFirstLine, the first line of the
    /// file comes first.
    /// </summary>
    public IReadOnlyList<FilePartSegment> Segments { get; init; } = [];

    /// <summary>
    /// The formulas behind the rows of the part, or null when nobody asked for them, or these rows hold none.
    /// </summary>
    public FileFormulas? Formulas { get; init; }

    /// <summary>
    /// How the part ended, or null when the runtime failed before it told.
    /// </summary>
    public FilePartEnd? End { get; init; }

    /// <summary>
    /// The request which reads the rest of a part which stopped at the character limit, or null when the part arrived whole.
    /// </summary>
    public FilePartRequest? RestOfPart { get; init; }

    /// <summary>
    /// Why reading the part failed, or NONE.
    /// </summary>
    public FileExtractionErrorCode FailureCode { get; init; } = FileExtractionErrorCode.NONE;

    /// <summary>
    /// The technical description of the failure, meant for logs and diagnostics.
    /// </summary>
    public string? FailureMessage { get; init; }

    /// <summary>
    /// The format the runtime identified by looking at the content, when it contradicts the file extension.
    /// </summary>
    public string? DetectedFormat { get; init; }

    /// <summary>
    /// The pages of the part which could not be read, while the rest of it could.
    /// </summary>
    public IReadOnlyList<int> FailedPages { get; init; } = [];

    /// <summary>
    /// The prompt injection attempts the runtime filtered out of the part, which were reported to the user already.
    /// </summary>
    public IReadOnlyList<PromptInjectionFinding> PromptInjectionFindings { get; init; } = [];

    /// <summary>
    /// How many passages the runtime filtered out of the part. Can exceed the number of findings, which is capped.
    /// </summary>
    public int PromptInjectionRedactedCount { get; init; }

    /// <summary>
    /// Gets a value indicating whether the part could be read.
    /// </summary>
    public bool IsSuccess => this.FailureCode is FileExtractionErrorCode.NONE;

    /// <summary>
    /// A part which could not be read.
    /// </summary>
    /// <param name="code">Why reading failed.</param>
    /// <param name="message">The technical description of the failure.</param>
    public static FilePart Failed(FileExtractionErrorCode code, string? message) => new() { FailureCode = code, FailureMessage = message };
}