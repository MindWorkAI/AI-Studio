namespace SharedTools;

/// <summary>
/// Why the files of a tool plugin cannot be hashed.
/// </summary>
public enum ToolPluginFileProblem
{
    /// <summary>
    /// The plugin contains a symbolic link or a junction.
    /// </summary>
    LINK,

    /// <summary>
    /// Two files of the plugin have names which differ only in their Unicode normalization.
    /// </summary>
    SAME_NAME,

    /// <summary>
    /// A file changed its length while it was read.
    /// </summary>
    CHANGED_WHILE_READING,

    /// <summary>
    /// The plugin has more files than ToolPluginFileLimits.MAX_FILES.
    /// </summary>
    TOO_MANY_FILES,
}