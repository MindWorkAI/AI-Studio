using AIStudio.Tools.FileReading;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

/// <summary>
/// What a search of a file found, as a tool returns it: no more hits than fit into the context window, see
/// FilePhraseSearcher.
/// </summary>
/// <param name="Facts">The facts about the file.</param>
/// <param name="Searched">The ranges of units searched, none for a file without units, such as a web page.</param>
/// <param name="Hits">The hits to return, in the order of the file.</param>
/// <param name="Next">The search which goes on behind this one, or null when it reached the end of the file.</param>
/// <param name="Issues">What the model learns about the search besides its hits, such as pages which could not be read.</param>
internal sealed record FoundPhrases(FileFacts Facts, IReadOnlyList<FilePartRange> Searched, IReadOnlyList<FilePhraseHit> Hits, FilePartRequest? Next, IReadOnlyList<string> Issues);