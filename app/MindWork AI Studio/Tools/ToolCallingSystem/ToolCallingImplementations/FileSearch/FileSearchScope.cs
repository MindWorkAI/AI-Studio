namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileSearch;

/// <summary>
/// Which folders Find Files searches.
/// </summary>
/// <remarks>
/// Stored and configured by name, so a member must never be renamed: an organization addresses these
/// in its configuration, and a user has one of them saved. The numbers behind the names are not
/// persisted anywhere.
/// </remarks>
public enum FileSearchScope
{
    /// <summary>
    /// The home folder of the user, together with the folders the user chose for the chat, e.g.,
    /// a drive outside of the home folder. This is the default, so that a question such as "Where is
    /// my last invoice?" works right away.
    /// </summary>
    HOME_FOLDER_AND_CHAT_FOLDERS,

    /// <summary>
    /// Only the folders the user chose for the chat. Without any, the tool is not offered.
    /// </summary>
    CHAT_FOLDERS_ONLY,
}