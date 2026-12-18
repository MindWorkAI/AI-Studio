namespace AIStudio.Tools.FileSearch;

/// <summary>
/// The folders a file search may look in, and the folders of the chat it may not.
/// </summary>
/// <param name="Roots">The folders to search, the home folder first, if it belongs to them.</param>
/// <param name="MissingFolders">The folders of the chat which do not exist on this computer, as the chat names them.</param>
/// <param name="ExcludedFolders">The folders of the chat which the exclusion list leaves out, as the chat names them.</param>
internal sealed record FileSearchRootSet(IReadOnlyList<FileSearchRoot> Roots, IReadOnlyList<string> MissingFolders, IReadOnlyList<string> ExcludedFolders);