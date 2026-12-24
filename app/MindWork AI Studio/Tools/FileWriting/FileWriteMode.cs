namespace AIStudio.Tools.FileWriting;

/// <summary>
/// What a writer does when the file exists already.
/// </summary>
public enum FileWriteMode
{
    /// <summary>
    /// Leave the file as it is, and write nothing.
    /// </summary>
    REFUSE,

    /// <summary>
    /// Replace its content.
    /// </summary>
    OVERWRITE,

    /// <summary>
    /// Add to its end.
    /// </summary>
    APPEND,
}