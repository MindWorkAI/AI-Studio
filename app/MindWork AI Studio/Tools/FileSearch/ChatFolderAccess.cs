namespace AIStudio.Tools.FileSearch;

/// <summary>
/// What the AI may do with the files in a folder of a chat.
/// </summary>
/// <remarks>
/// Stored by name with the chat, so a member must never be renamed. The first one counts while a stored chat names none,
/// so it has to be the one which allows the least.
/// </remarks>
public enum ChatFolderAccess
{
    /// <summary>
    /// The AI finds and reads the files in the folder, but writes nothing into it.
    /// </summary>
    READ,

    /// <summary>
    /// The AI finds and reads the files in the folder, and writes files into it.
    /// </summary>
    READ_AND_WRITE,
}