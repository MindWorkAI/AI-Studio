namespace AIStudio.Tools.FileSearch;

/// <summary>
/// The folders a file search may look in, and the folders it may not.
/// </summary>
/// <param name="Roots">The folders to search: the fixed folders first, in their order, then the folders of the chat, then the write folder while the AI may write into it, see FilesRoots.</param>
/// <param name="MissingFolders">The folders of the chat which do not exist on this computer, as the chat names them.</param>
/// <param name="ExcludedFolders">The folders of the chat which the exclusion list leaves out, as the chat names them.</param>
/// <param name="MissingFixedFolders">The fixed folders which name no folder of this computer, or one which does not exist right now.</param>
/// <param name="ExcludedFixedFolders">The fixed folders which the exclusion list leaves out.</param>
internal sealed record FileSearchRootSet(
    IReadOnlyList<FileSearchRoot> Roots,
    IReadOnlyList<string> MissingFolders,
    IReadOnlyList<string> ExcludedFolders,
    IReadOnlyList<FolderListEntry> MissingFixedFolders,
    IReadOnlyList<FolderListEntry> ExcludedFixedFolders)
{
    /// <summary>
    /// No folder at all, e.g., before the settings of the tool are loaded.
    /// </summary>
    public static readonly FileSearchRootSet EMPTY = new([], [], [], [], []);
}