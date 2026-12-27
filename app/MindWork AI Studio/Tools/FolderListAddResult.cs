namespace AIStudio.Tools;

/// <summary>
/// What became of a folder the user chose for a list of folders, see FolderList.TryAdd.
/// </summary>
internal enum FolderListAddResult
{
    /// <summary>
    /// The folder joined the list.
    /// </summary>
    ADDED,

    /// <summary>
    /// The list names the folder already, maybe through a placeholder such as ~.
    /// </summary>
    ALREADY_LISTED,

    /// <summary>
    /// The path of the folder holds a character which separates the entries of a list, such as a semicolon.
    /// </summary>
    SEPARATOR_IN_PATH,
}