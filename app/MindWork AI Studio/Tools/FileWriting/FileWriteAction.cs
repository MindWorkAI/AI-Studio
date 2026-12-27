namespace AIStudio.Tools.FileWriting;

/// <summary>
/// What writing a file does to the computer of the user, as the file stands right now, see FileWritePlan.
/// </summary>
public enum FileWriteAction
{
    /// <summary>
    /// The file does not exist yet and comes into being.
    /// </summary>
    CREATE,

    /// <summary>
    /// The file exists, and its content is replaced.
    /// </summary>
    OVERWRITE,

    /// <summary>
    /// The file exists and keeps its content, and more is added to its end.
    /// </summary>
    APPEND,
}