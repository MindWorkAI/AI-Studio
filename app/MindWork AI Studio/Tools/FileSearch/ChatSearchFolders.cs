namespace AIStudio.Tools.FileSearch;

/// <summary>
/// Decides which folders the user may add to a chat, and with which right.
/// </summary>
/// <remarks>
/// Every way a folder reaches a chat goes through here: the folder dialog of the tool selection, a
/// folder dropped onto the chat, and the confirmation of a call. So each refuses the same folders for
/// the same reasons, and the chat keeps each folder once, under its full path.
/// </remarks>
internal static class ChatSearchFolders
{
    /// <summary>
    /// The right which a folder gets when the user adds it to a chat.
    /// </summary>
    /// <remarks>
    /// Whoever lets the AI write files and then adds a folder most likely wants the files there. Without a tool which
    /// writes, the user thought of reading only, so a tool selected later on must not write there on its own.
    /// </remarks>
    /// <param name="writesFiles">Whether the AI writes files in the chat, see ToolSelectionRules.COLLECTIONS_WRITING_FILES.</param>
    public static ChatFolderAccess DefaultAccess(bool writesFiles) => writesFiles ? ChatFolderAccess.READ_AND_WRITE : ChatFolderAccess.READ;

    /// <summary>
    /// Adds folders to those a chat already searches, as far as they may be searched.
    /// </summary>
    /// <remarks>
    /// A folder which does not exist, or which the exclusion list leaves out, is refused: unlike a
    /// folder chosen earlier, which may come back or no longer be excluded, the user would not know
    /// why a folder added right now never yields a file. A folder the chat already has stays as it is,
    /// with the right the user gave it.
    /// </remarks>
    /// <param name="chosenFolders">The folders of the chat so far.</param>
    /// <param name="newFolders">The folders to add, in the order the user chose them.</param>
    /// <param name="access">What the AI may do in the folders to add.</param>
    /// <param name="homeFolder">The home folder of the user, or null when there is none. The exclusion check needs it.</param>
    /// <param name="exclusions">The parsed list of excluded files and folders.</param>
    /// <returns>The folders of the chat from now on, and what became of each folder to add.</returns>
    public static ChatSearchFolderAdditions Add(IReadOnlyList<ChatFolder> chosenFolders, IReadOnlyList<string> newFolders, ChatFolderAccess access, string? homeFolder, IReadOnlyList<string> exclusions)
    {
        var folders = new List<ChatFolder>(chosenFolders);
        var knownPaths = new HashSet<string>(PathTools.COMPARER);
        foreach (var chosenFolder in chosenFolders)
        {
            if (FileSearchRoots.NormalizeFolderPath(chosenFolder.Path) is { } fullPath)
                knownPaths.Add(fullPath);
        }

        var added = new List<string>();
        var alreadyChosen = new List<string>();
        var missing = new List<string>();
        var excluded = new List<string>();
        foreach (var newFolder in newFolders)
        {
            var fullPath = FileSearchRoots.NormalizeFolderPath(newFolder);
            if (fullPath is null || !Directory.Exists(fullPath))
                missing.Add(newFolder);
            else if (knownPaths.Contains(fullPath))
                alreadyChosen.Add(fullPath);
            else if (FileSearchRoots.IsExcludedFolder(fullPath, homeFolder, exclusions))
                excluded.Add(fullPath);
            else
            {
                knownPaths.Add(fullPath);
                folders.Add(new ChatFolder { Path = fullPath, Access = access });
                added.Add(fullPath);
            }
        }

        return new ChatSearchFolderAdditions(folders, added, alreadyChosen, missing, excluded);
    }

    /// <summary>
    /// Gives the AI a right in a folder of a chat, after the user chose the folder on the confirmation of a call.
    /// </summary>
    /// <remarks>
    /// Changes the list itself rather than replacing it: a copy of the thread, such as the one the chat shows while its
    /// answer is written elsewhere, shares the list, and the call reads it when it runs. The right only ever grows: a
    /// search in a folder into which the AI may write takes nothing away.
    /// </remarks>
    /// <param name="folders">The folders of the chat.</param>
    /// <param name="folderPath">The full path of the folder, which joins the chat when it is none of its folders yet.</param>
    /// <param name="access">What the call needs to do there.</param>
    public static void Allow(List<ChatFolder> folders, string folderPath, ChatFolderAccess access)
    {
        var index = folders.FindIndex(folder => string.Equals(FileSearchRoots.NormalizeFolderPath(folder.Path), folderPath, PathTools.COMPARISON));
        if (index < 0)
            folders.Add(new ChatFolder { Path = folderPath, Access = access });
        else if (access is ChatFolderAccess.READ_AND_WRITE)
            folders[index] = folders[index] with { Access = access };
    }

    /// <summary>
    /// Switches a folder of a chat between reading only and reading and writing.
    /// </summary>
    /// <param name="folders">The folders of the chat.</param>
    /// <param name="folder">The folder to switch.</param>
    /// <returns>The folders of the chat from now on, in the same order.</returns>
    public static List<ChatFolder> ToggleAccess(IReadOnlyList<ChatFolder> folders, ChatFolder folder) => folders
        .Select(other => other == folder ? other with { Access = other.Access is ChatFolderAccess.READ_AND_WRITE ? ChatFolderAccess.READ : ChatFolderAccess.READ_AND_WRITE } : other)
        .ToList();
}