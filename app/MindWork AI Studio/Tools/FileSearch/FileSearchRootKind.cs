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

    /// <summary>
    /// The write folder of the settings. The Files tools reach it while a tool may write into it, see FileWriteRootSet.FindReadableRoots.
    /// For work which runs out of sight, the folder which AI Studio keeps for its files instead, see FileWriteScope.OwnFolder.
    /// </summary>
    WRITE,
}