using AIStudio.Chat;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// Finds the folders which the Files tools reach in a chat.
/// </summary>
/// <remarks>
/// The one place which answers this for every tool of the collection, so that no tool reaches a file which another one
/// would not find. The tools ask anew for every call: the user may change the folders of the chat or the settings
/// meanwhile, or a folder may be gone.<br/><br/>
/// Where the AI may write, it may read as well. So while a request offers a tool which writes files, the folder for new
/// files counts here too, whatever the search scope of the settings says. Otherwise, the AI could not answer a question
/// about a file it just wrote.
/// </remarks>
internal static class FilesRoots
{
    /// <summary>
    /// Finds the folders which the tools reach in a request.
    /// </summary>
    /// <param name="toolSettingsService">Reads the settings of the tools which write files.</param>
    /// <param name="defaultWriteFolder">The write folder which counts while the settings name none.</param>
    /// <param name="settingsValues">The values of the settings of the Files tools.</param>
    /// <param name="context">The request.</param>
    /// <returns>The folders the tools reach, and the folders of the chat which they cannot reach.</returns>
    internal static async Task<FileSearchRootSet> ResolveAsync(ToolSettingsService toolSettingsService, DefaultWriteFolder defaultWriteFolder, IReadOnlyDictionary<string, string> settingsValues, ToolResolutionContext context) =>
        Resolve(settingsValues, context.ChatThread, FolderList.HomeFolder, await LoadWritingAsync(toolSettingsService, defaultWriteFolder, context.ChatThread, context.CandidateToolIds ?? Enumerable.Empty<string>()));

    /// <summary>
    /// Finds the folders which a call reaches.
    /// </summary>
    /// <param name="toolSettingsService">Reads the settings of the tools which write files.</param>
    /// <param name="defaultWriteFolder">The write folder which counts while the settings name none.</param>
    /// <param name="context">The call.</param>
    /// <returns>The folders the tools reach, and the folders of the chat which they cannot reach.</returns>
    internal static async Task<FileSearchRootSet> ResolveAsync(ToolSettingsService toolSettingsService, DefaultWriteFolder defaultWriteFolder, ToolExecutionContext context) =>
        Resolve(context.SettingsValues, context.ChatThread, FolderList.HomeFolder, await LoadWritingAsync(toolSettingsService, defaultWriteFolder, context.ChatThread, context.OfferedToolDefinitions.Select(definition => definition.Id)));

    /// <summary>
    /// Finds the folders which a call will reach, for its confirmation.
    /// </summary>
    /// <param name="toolSettingsService">Reads the settings of the tools which write files.</param>
    /// <param name="defaultWriteFolder">The write folder which counts while the settings name none.</param>
    /// <param name="context">What the call would run with.</param>
    /// <returns>The folders the tools reach, and the folders of the chat which they cannot reach.</returns>
    internal static async Task<FileSearchRootSet> ResolveAsync(ToolSettingsService toolSettingsService, DefaultWriteFolder defaultWriteFolder, ToolCallDescriptionContext context) =>
        Resolve(context.SettingsValues, context.ChatThread, FolderList.HomeFolder, await LoadWritingAsync(toolSettingsService, defaultWriteFolder, context));

    /// <summary>
    /// Finds out where the tools of the same request write files, for the confirmation of a call.
    /// </summary>
    /// <param name="toolSettingsService">Reads the settings of the tools which write files.</param>
    /// <param name="defaultWriteFolder">The write folder which counts while the settings name none.</param>
    /// <param name="context">What the call would run with.</param>
    /// <returns>Where they write; null when the request offers none of them.</returns>
    internal static Task<FileWritingAccess?> LoadWritingAsync(ToolSettingsService toolSettingsService, DefaultWriteFolder defaultWriteFolder, ToolCallDescriptionContext context) =>
        LoadWritingAsync(toolSettingsService, defaultWriteFolder, context.ChatThread, context.OfferedToolDefinitions.Select(definition => definition.Id));

    //
    // Without the tools of a request, nobody knows whether it writes files. Then, the folders for reading count alone,
    // since a folder too many would open files which the settings keep closed:
    //
    private static async Task<FileWritingAccess?> LoadWritingAsync(ToolSettingsService toolSettingsService, DefaultWriteFolder defaultWriteFolder, ChatThread chatThread, IEnumerable<string> toolIds) =>
        toolIds.Any(ToolSelectionRules.TOOLS_WRITING_FILES.Contains) ? await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, chatThread, defaultWriteFolder) : null;

    /// <summary>
    /// Finds the folders a call in this chat reaches, as the settings of the tools have them.
    /// </summary>
    /// <param name="settingsValues">The values of the settings of the tools.</param>
    /// <param name="chatThread">The chat, for the folders the user chose for it.</param>
    /// <param name="homeFolder">The home folder of the user, or null when there is none.</param>
    /// <param name="writing">Where the tools of the same request write files; null when it offers none of them.</param>
    /// <returns>The folders the tools reach, and the folders of the chat which they cannot reach.</returns>
    internal static FileSearchRootSet Resolve(IReadOnlyDictionary<string, string> settingsValues, ChatThread chatThread, string? homeFolder, FileWritingAccess? writing = null) => Resolve(FilesToolSettings.Read(settingsValues), chatThread.Folders, homeFolder, writing, chatThread.RuntimeFileWriteScope);

    /// <summary>
    /// Finds the folders the tools reach.
    /// </summary>
    /// <param name="settings">The settings of the tools.</param>
    /// <param name="chatFolders">The folders the user chose for the chat, as full paths.</param>
    /// <param name="homeFolder">The home folder of the user, or null when there is none.</param>
    /// <param name="writing">Where the tools of the same request write files; null when it offers none of them.</param>
    /// <param name="scope">The limits of the work behind the chat, for the folder AI Studio keeps for its files; null when it has none.</param>
    /// <returns>The folders the tools reach, and the folders of the chat which they cannot reach.</returns>
    internal static FileSearchRootSet Resolve(FilesToolSettings settings, IReadOnlyList<ChatFolder> chatFolders, string? homeFolder, FileWritingAccess? writing = null, FileWriteScope? scope = null)
    {
        var roots = FileSearchRoots.Resolve(homeFolder, FolderList.Resolve(settings.FixedFolders, homeFolder), [..chatFolders.Select(folder => folder.Path)], settings.Exclusions);
        if (writing is not null)
            return roots with { Roots = writing.WithChatFolders(chatFolders).Roots.FindReadableRoots(settings.Exclusions) };

        // Whoever checks the files of the work writes none, but has to find them under the same path:
        var ownRoot = FileWriteRoots.FindOwnFolder(scope, homeFolder, roots.Roots);
        return ownRoot is null || roots.Roots.Contains(ownRoot) || !Directory.Exists(ownRoot.FolderPath) ? roots : roots with { Roots = [..roots.Roots, ownRoot] };
    }
}