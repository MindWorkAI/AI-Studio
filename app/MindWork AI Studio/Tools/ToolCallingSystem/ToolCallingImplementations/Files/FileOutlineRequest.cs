using AIStudio.Tools.FileSearch;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// The page of the outline of a file which the model asked File Outline for.
/// </summary>
/// <param name="File">The file, as its path resolved in the folders of the tools.</param>
/// <param name="Page">The page of the outline, from 1.</param>
internal sealed record FileOutlineRequest(FileSearchFile File, int Page);