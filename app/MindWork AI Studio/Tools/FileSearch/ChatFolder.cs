namespace AIStudio.Tools.FileSearch;

/// <summary>
/// A folder which the AI reaches in a chat, together with what it may do there.
/// </summary>
/// <remarks>
/// Stored with the chat, see ChatThread.Folders. What the AI may do counts for the subfolders as well, unless one of them
/// is a folder of the chat itself: then its own right counts there.
/// </remarks>
public sealed record ChatFolder
{
    /// <summary>
    /// The full path of the folder. It stays absolute, since the folder belongs to the user.
    /// </summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>
    /// What the AI may do with the files in the folder.
    /// </summary>
    public ChatFolderAccess Access { get; set; }
}