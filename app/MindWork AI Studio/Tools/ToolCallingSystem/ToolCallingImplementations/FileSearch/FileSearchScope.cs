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
    /// The fixed folders of the settings, together with the folders the user chose for the chat, e.g.,
    /// a drive outside of the home folder. This is the default, and so is the home folder of the user
    /// as the only fixed folder, so that a question such as "Where is my last invoice?" works right
    /// away. An organization whose profile folders hold nothing to search names other folders instead.
    /// </summary>
    FIXED_FOLDERS_AND_CHAT_FOLDERS,

    /// <summary>
    /// Only the folders the user chose for the chat. Without any, the tool is not offered.
    /// </summary>
    CHAT_FOLDERS_ONLY,
}