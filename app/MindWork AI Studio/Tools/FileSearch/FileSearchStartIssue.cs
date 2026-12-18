namespace AIStudio.Tools.FileSearch;

/// <summary>
/// Why a file search cannot begin in a folder inside one of the folders to search.
/// </summary>
public enum FileSearchStartIssue
{
    /// <summary>
    /// The search can begin there.
    /// </summary>
    NONE,

    /// <summary>
    /// The path is no relative path which stays inside the folder, cf. PathTools.TryResolveInsideDirectory.
    /// </summary>
    INVALID_PATH,

    /// <summary>
    /// The folder does not exist.
    /// </summary>
    NOT_FOUND,

    /// <summary>
    /// The folder, or a folder on the way to it, is hidden or excluded.
    /// </summary>
    LEFT_OUT
}