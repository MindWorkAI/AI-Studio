namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// A stored file which vanished from the disk only since it was renamed or moved within its data source.
/// </summary>
/// <param name="OldPath">The path the index stores the file under.</param>
/// <param name="Record">What the index stores about the file.</param>
/// <param name="File">The file under its new name.</param>
internal sealed record RenamedFile(string OldPath, EmbeddedFileRecord Record, FileInfo File);