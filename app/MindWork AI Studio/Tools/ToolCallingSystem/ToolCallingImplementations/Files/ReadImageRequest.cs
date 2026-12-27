using AIStudio.Tools.FileSearch;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// The image a call of Read Image asks for.
/// </summary>
/// <param name="File">The image file.</param>
/// <param name="Question">What the model wants to know about the image besides its description; empty for nothing in particular.</param>
internal sealed record ReadImageRequest(FileSearchFile File, string Question);