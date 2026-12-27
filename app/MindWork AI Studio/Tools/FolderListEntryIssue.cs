namespace AIStudio.Tools;

/// <summary>
/// Why an entry of a list of folders names no folder on this computer, see FolderList.Resolve.
/// </summary>
internal enum FolderListEntryIssue
{
    /// <summary>
    /// The entry names a folder of this computer; whether the folder exists is another question.
    /// </summary>
    NONE,

    /// <summary>
    /// The entry names its folder neither by a full path nor by a placeholder, e.g., Documents.
    /// </summary>
    NO_FULL_PATH,

    /// <summary>
    /// The entry starts with ~, but the system names no home folder of the user.
    /// </summary>
    NO_HOME_FOLDER,

    /// <summary>
    /// The entry holds an environment variable, such as %USERPROFILE%, which is not set on this computer.
    /// </summary>
    VARIABLE_NOT_SET,

    /// <summary>
    /// The entry is a full path of another operating system, e.g., C:\Data on a Mac.
    /// </summary>
    NO_PATH_OF_THIS_SYSTEM,
}