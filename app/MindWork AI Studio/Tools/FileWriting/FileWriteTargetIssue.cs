namespace AIStudio.Tools.FileWriting;

/// <summary>
/// Why a path which somebody else wrote, such as a model, names no file which may be written, see FileWriteRoots.TryResolveTarget.
/// </summary>
public enum FileWriteTargetIssue
{
    /// <summary>
    /// The path names a file which may be written.
    /// </summary>
    NONE,

    /// <summary>
    /// The path begins with none of the labels of the known folders.
    /// </summary>
    UNKNOWN_FOLDER,

    /// <summary>
    /// The path lies in a folder which the tools may read, but not write into.
    /// </summary>
    READ_ONLY_FOLDER,

    /// <summary>
    /// The part after the label is no relative path, e.g., because it is absolute, contains a '..' segment, or begins with '~'.
    /// </summary>
    INVALID_PATH,

    /// <summary>
    /// A new name along the path is one which not every system accepts, see PortableFileNames.
    /// </summary>
    INVALID_NAME,

    /// <summary>
    /// The name of the file is too long.
    /// </summary>
    NAME_TOO_LONG,

    /// <summary>
    /// A link along the path leads outside of the folder of its label.
    /// </summary>
    LEADS_OUTSIDE,

    /// <summary>
    /// The path names a folder, or ends with a slash.
    /// </summary>
    NOT_A_FILE,

    /// <summary>
    /// The path leads through a file as if it were a folder.
    /// </summary>
    FOLDER_IS_A_FILE,

    /// <summary>
    /// The file, a folder on the way to it, or the place a link leads to is hidden or excluded.
    /// </summary>
    LEFT_OUT,

    /// <summary>
    /// The file would lie in a folder of AI Studio or of the operating system, see ProtectedFolders.
    /// </summary>
    PROTECTED_FOLDER,
}