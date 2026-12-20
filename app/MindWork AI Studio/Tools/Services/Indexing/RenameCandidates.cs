namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// Stored files which vanished from the disk, and new files of the same size, time of the last
/// write, and extension, any of which may be one of them under another name.
/// </summary>
/// <param name="OldPaths">The paths the index stores the vanished files under, sorted.</param>
/// <param name="NewFiles">The files the index does not know yet, sorted by their paths.</param>
/// <param name="ComparesContent">Whether the index knows the hash of the content of every vanished file, so the new ones are told apart by theirs.</param>
internal sealed record RenameCandidates(IReadOnlyList<string> OldPaths, IReadOnlyList<FileInfo> NewFiles, bool ComparesContent);