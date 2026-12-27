using AIStudio.Tools.FileReading;
using AIStudio.Tools.FileSearch;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// A call of Search In File, as SearchInFileTool.ReadRequest read it.
/// </summary>
/// <param name="File">The file to search.</param>
/// <param name="Phrases">The phrases to find, trimmed, as the model passed them.</param>
/// <param name="Part">The part of the file to search, see FilePartRequest.</param>
internal sealed record SearchInFileRequest(FileSearchFile File, IReadOnlyList<string> Phrases, FilePartRequest Part);