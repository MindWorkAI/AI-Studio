namespace AIStudio.Tools.FileSearch;

/// <summary>
/// A folder the file search looks in, with the label the model knows it by.
/// </summary>
/// <remarks>
/// The model never sees the full path, which holds the name of the user on most systems. It names
/// the folder by its label, and the paths of the files it finds begin with it.
/// </remarks>
/// <param name="Label">What the model calls the folder: ~ for the home folder, else the name of the folder, with a number when two folders share a name.</param>
/// <param name="FolderPath">The full path of the folder.</param>
/// <param name="IsHomeFolder">Whether the folder is the home folder of the user.</param>
/// <param name="Kind">Whether the folder is a fixed folder of the settings or one the user chose for the chat.</param>
internal sealed record FileSearchRoot(string Label, string FolderPath, bool IsHomeFolder, FileSearchRootKind Kind);