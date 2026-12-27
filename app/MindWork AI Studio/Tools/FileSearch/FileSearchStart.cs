namespace AIStudio.Tools.FileSearch;

/// <summary>
/// Where a file search begins: a folder to search, or a folder inside it.
/// </summary>
/// <param name="Root">The folder the paths of the files begin with.</param>
/// <param name="FolderPath">The full path of the folder the search begins in: the folder itself, or a folder inside it.</param>
internal sealed record FileSearchStart(FileSearchRoot Root, string FolderPath);