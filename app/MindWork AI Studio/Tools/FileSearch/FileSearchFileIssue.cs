namespace AIStudio.Tools.FileSearch;

/// <summary>
/// Why a path which somebody else wrote, such as a model, names no file the Files tools may read, see FileSearchRoots.TryResolveFile.
/// </summary>
public enum FileSearchFileIssue
{
    /// <summary>
    /// The path names a file the tools may read.
    /// </summary>
    NONE,

    /// <summary>
    /// The path begins with none of the labels of the folders the tools reach.
    /// </summary>
    UNKNOWN_FOLDER,

    /// <summary>
    /// The part after the label is no relative path, e.g., because it is absolute, contains a '..' segment, or begins with '~'.
    /// </summary>
    INVALID_PATH,

    /// <summary>
    /// A link along the path leads outside of the folder of its label.
    /// </summary>
    LEADS_OUTSIDE,

    /// <summary>
    /// Neither a file nor a folder exists there.
    /// </summary>
    NOT_FOUND,

    /// <summary>
    /// The path names a folder.
    /// </summary>
    NOT_A_FILE,

    /// <summary>
    /// The file, a folder on the way to it, or the file a link leads to is hidden or excluded.
    /// </summary>
    LEFT_OUT
}