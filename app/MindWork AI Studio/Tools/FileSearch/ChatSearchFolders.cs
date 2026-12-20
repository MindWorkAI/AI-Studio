namespace AIStudio.Tools.FileSearch;

/// <summary>
/// Decides which folders the user may add to the file search of a chat.
/// </summary>
/// <remarks>
/// Every way a folder reaches a chat goes through here: the folder dialog of the tool selection, a
/// folder dropped onto the chat, and the confirmation of a call. So each refuses the same folders for
/// the same reasons, and the chat keeps each folder once, under its full path.
/// </remarks>
internal static class ChatSearchFolders
{
    /// <summary>
    /// Adds folders to those a chat already searches, as far as they may be searched.
    /// </summary>
    /// <remarks>
    /// A folder which does not exist, or which the exclusion list leaves out, is refused: unlike a
    /// folder chosen earlier, which may come back or no longer be excluded, the user would not know
    /// why a folder added right now never yields a file. A folder the chat already has stays where it
    /// is.
    /// </remarks>
    /// <param name="chosenFolders">The folders the chat searches so far, as full paths.</param>
    /// <param name="newFolders">The folders to add, in the order the user chose them.</param>
    /// <param name="homeFolder">The home folder of the user, or null when there is none. The exclusion check needs it.</param>
    /// <param name="exclusions">The parsed list of excluded files and folders.</param>
    /// <returns>The folders the chat searches from now on, and what became of each folder to add.</returns>
    public static ChatSearchFolderAdditions Add(IReadOnlyList<string> chosenFolders, IReadOnlyList<string> newFolders, string? homeFolder, IReadOnlyList<string> exclusions)
    {
        var folders = new List<string>(chosenFolders);
        var knownPaths = new HashSet<string>(PathTools.COMPARER);
        foreach (var chosenFolder in chosenFolders)
        {
            if (FileSearchRoots.NormalizeFolderPath(chosenFolder) is { } fullPath)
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
                folders.Add(fullPath);
                added.Add(fullPath);
            }
        }

        return new ChatSearchFolderAdditions(folders, added, alreadyChosen, missing, excluded);
    }
}