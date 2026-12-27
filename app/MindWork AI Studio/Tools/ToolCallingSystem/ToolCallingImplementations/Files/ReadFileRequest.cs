using AIStudio.Tools.FileReading;
using AIStudio.Tools.FileSearch;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// The part of a file which the model asked Read File to read.
/// </summary>
/// <param name="File">The file, as its path resolved in the folders of the tools.</param>
/// <param name="Part">The part of it to read.</param>
internal sealed record ReadFileRequest(FileSearchFile File, FilePartRequest Part);