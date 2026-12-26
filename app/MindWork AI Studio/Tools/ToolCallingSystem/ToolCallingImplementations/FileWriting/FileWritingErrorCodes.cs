namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// The codes by which a model tells apart why a tool wrote no file, see ToolExecutionBlockedException.ErrorCode.
/// </summary>
internal static class FileWritingErrorCodes
{
    /// <summary>
    /// The path names no file which may be written.
    /// </summary>
    public const string PATH_NOT_ALLOWED = "PATH_NOT_ALLOWED";

    /// <summary>
    /// The file exists, and the call did not say what to do then.
    /// </summary>
    public const string EXISTS = "EXISTS";

    /// <summary>
    /// The call would replace a file whose content the AI does not know as it is now.
    /// </summary>
    public const string NOT_READ = "NOT_READ";

    /// <summary>
    /// The file would become larger than the settings allow.
    /// </summary>
    public const string TOO_LARGE = "TOO_LARGE";

    /// <summary>
    /// The system did not let AI Studio write the file.
    /// </summary>
    public const string NOT_WRITABLE = "NOT_WRITABLE";

    /// <summary>
    /// Another call writes the same file right now.
    /// </summary>
    public const string BUSY = "BUSY";

    /// <summary>
    /// The work the call belongs to used up what it may write, see FileWriteScope.
    /// </summary>
    public const string BUDGET_EXCEEDED = "BUDGET_EXCEEDED";

    /// <summary>
    /// The call would do more than the user confirmed, since the file changed after the question.
    /// </summary>
    public const string NOT_CONFIRMED = "NOT_CONFIRMED";

    /// <summary>
    /// The tool cannot write files of this kind.
    /// </summary>
    public const string UNSUPPORTED_FORMAT = "UNSUPPORTED_FORMAT";

    /// <summary>
    /// The existing file, to which the call would add, holds no text in UTF-8.
    /// </summary>
    public const string NOT_TEXT = "NOT_TEXT";

    /// <summary>
    /// The existing table, to which the call would add rows, has other columns, or ends in the middle of a field.
    /// </summary>
    public const string TABLE_MISMATCH = "TABLE_MISMATCH";

    /// <summary>
    /// The document needs Pandoc, which this computer lacks or has only in a version which is too old.
    /// </summary>
    public const string PANDOC_MISSING = "PANDOC_MISSING";

    /// <summary>
    /// No document came about from the text.
    /// </summary>
    public const string NOT_CREATED = "NOT_CREATED";

    /// <summary>
    /// The document template does not exist, cannot be read, or does not take what the call passed for it.
    /// </summary>
    public const string TEMPLATE_INVALID = "TEMPLATE_INVALID";
}