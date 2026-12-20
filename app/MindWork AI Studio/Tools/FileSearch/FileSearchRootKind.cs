namespace AIStudio.Tools.FileSearch;

/// <summary>
/// Where a folder of the file search comes from.
/// </summary>
internal enum FileSearchRootKind
{
    /// <summary>
    /// A fixed folder of the settings of the tool, which every chat searches, e.g., the home folder.
    /// </summary>
    FIXED,

    /// <summary>
    /// A folder the user chose for the chat.
    /// </summary>
    CHAT,
}