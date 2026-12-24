using AIStudio.Tools.FileWriting;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// The file the model asked to write, see WriteFileTool.ReadRequest.
/// </summary>
/// <param name="Path">The path, as the model wrote it.</param>
/// <param name="Content">The text for the file, exactly as the model wrote it.</param>
/// <param name="Mode">What to do when the file exists.</param>
internal sealed record WriteFileRequest(string Path, string Content, FileWriteMode Mode);