using AIStudio.Chat;

namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// An image attached to a chat with the number under which the model knows it, see AttachedImageService.ImagesOf.
/// </summary>
/// <param name="Number">The number, starting at 1 and counting on through the whole chat.</param>
/// <param name="Attachment">The image.</param>
public sealed record NumberedImage(int Number, FileAttachment Attachment);