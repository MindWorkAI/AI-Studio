using AIStudio.Chat;
using AIStudio.Tools.FileSearch;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// Finds the folders which the Files tools reach in a chat.
/// </summary>
/// <remarks>
/// The one place which answers this for every tool of the collection, so that no tool reaches a file which another one
/// would not find. The tools ask anew for every call: the user may change the folders of the chat or the settings
/// meanwhile, or a folder may be gone.
/// </remarks>
internal static class FilesRoots
{
    /// <summary>
    /// Finds the folders a call in this chat reaches, as the settings of the tools have them.
    /// </summary>
    /// <param name="settingsValues">The values of the settings of the tools.</param>
    /// <param name="chatThread">The chat, for the folders the user chose for it.</param>
    /// <param name="homeFolder">The home folder of the user, or null when there is none.</param>
    /// <returns>The folders the tools reach, and the folders of the chat which they cannot reach.</returns>
    internal static FileSearchRootSet Resolve(IReadOnlyDictionary<string, string> settingsValues, ChatThread chatThread, string? homeFolder) => Resolve(FilesToolSettings.Read(settingsValues), chatThread.SearchFolders, homeFolder);

    /// <summary>
    /// Finds the folders the tools reach.
    /// </summary>
    /// <param name="settings">The settings of the tools.</param>
    /// <param name="chatFolders">The folders the user chose for the chat, as full paths.</param>
    /// <param name="homeFolder">The home folder of the user, or null when there is none.</param>
    /// <returns>The folders the tools reach, and the folders of the chat which they cannot reach.</returns>
    internal static FileSearchRootSet Resolve(FilesToolSettings settings, IReadOnlyList<string> chatFolders, string? homeFolder) =>
        FileSearchRoots.Resolve(homeFolder, FolderList.Resolve(settings.FixedFolders, homeFolder), chatFolders, settings.Exclusions);
}