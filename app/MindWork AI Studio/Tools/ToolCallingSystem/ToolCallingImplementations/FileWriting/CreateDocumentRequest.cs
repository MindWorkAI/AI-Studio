using AIStudio.Tools.FileWriting;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// The document the model asked to create, see CreateDocumentTool.ReadRequest.
/// </summary>
/// <param name="Path">The path, as the model wrote it.</param>
/// <param name="Content">The text of the document as Markdown, exactly as the model wrote it.</param>
/// <param name="Mode">What to do when the file exists; never APPEND, since a document is always written as a whole.</param>
internal sealed record CreateDocumentRequest(string Path, string Content, FileWriteMode Mode);