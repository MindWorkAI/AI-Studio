namespace AIStudio.Tools.FileWriting;

/// <summary>
/// What a tool call lets the AI know of a file, as the file was then.
/// </summary>
/// <param name="File">The file. For a call which read it, as it was before the call read it: a change in between then counts as one the AI has not seen.</param>
/// <param name="Parts">The parts of the file the AI knows.</param>
public sealed record KnownFileContent(FileState File, IReadOnlyList<KnownFilePart> Parts);