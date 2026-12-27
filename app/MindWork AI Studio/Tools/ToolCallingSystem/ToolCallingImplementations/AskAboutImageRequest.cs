using AIStudio.Tools.ImageDescriptions;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;

/// <summary>
/// What a call of Ask About Attached Image asks for.
/// </summary>
/// <param name="Image">The attached image.</param>
/// <param name="Question">What the model wants to know about it.</param>
internal sealed record AskAboutImageRequest(NumberedImage Image, string Question);