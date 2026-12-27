namespace AIStudio.Tools.FileSearch;

/// <summary>
/// A file which the Files tools may read, as FileSearchRoots.TryResolveFile found it.
/// </summary>
/// <param name="Root">The folder of the label the path begins with.</param>
/// <param name="DisplayPath">The path as the model knows it, with the label and the names on the computer of the user, as Find Files writes it.</param>
/// <param name="FullPath">The full path of the file.</param>
internal sealed record FileSearchFile(FileSearchRoot Root, string DisplayPath, string FullPath);