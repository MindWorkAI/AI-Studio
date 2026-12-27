namespace AIStudio.Tools.FileSearch;

/// <summary>
/// A file the file search found.
/// </summary>
/// <param name="Root">The folder the search found the file in.</param>
/// <param name="DisplayPath">The path the model sees: the label of its folder, then the path inside it, with / between the names, e.g., ~/Documents/Invoice.pdf.</param>
/// <param name="FullPath">The full path of the file, which never goes to the model.</param>
/// <param name="SizeBytes">The size of the file.</param>
/// <param name="LastModifiedUtc">The time of the last change, in UTC.</param>
internal sealed record FileSearchHit(FileSearchRoot Root, string DisplayPath, string FullPath, long SizeBytes, DateTime LastModifiedUtc);