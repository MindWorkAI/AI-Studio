namespace AIStudio.Tools.FileSearch;

/// <summary>
/// What became of folders the user wanted to add to a chat.
/// </summary>
/// <param name="Folders">The folders of the chat from now on, the new ones last.</param>
/// <param name="Added">The folders which were added, as full paths.</param>
/// <param name="AlreadyChosen">The folders the chat had already, as full paths.</param>
/// <param name="Missing">The folders which do not exist, as they were given.</param>
/// <param name="Excluded">The folders which the exclusion list leaves out, as full paths.</param>
internal sealed record ChatSearchFolderAdditions(IReadOnlyList<ChatFolder> Folders, IReadOnlyList<string> Added, IReadOnlyList<string> AlreadyChosen, IReadOnlyList<string> Missing, IReadOnlyList<string> Excluded);