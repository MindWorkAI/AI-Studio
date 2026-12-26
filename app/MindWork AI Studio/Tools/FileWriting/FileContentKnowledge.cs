namespace AIStudio.Tools.FileWriting;

/// <summary>
/// How much of what a file holds right now the AI knows, see KnownFileContents.
/// </summary>
public enum FileContentKnowledge
{
    /// <summary>
    /// The AI has neither read nor written the file as it is now.
    /// </summary>
    NONE,

    /// <summary>
    /// The AI knows some of it, e.g., the first rows of a long table.
    /// </summary>
    PART,

    /// <summary>
    /// The AI knows all of it.
    /// </summary>
    WHOLE,
}