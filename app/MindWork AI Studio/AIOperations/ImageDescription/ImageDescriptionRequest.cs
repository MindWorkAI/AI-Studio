using AIStudio.Chat;

namespace AIStudio.AIOperations.ImageDescription;

/// <summary>
/// An image for a model to describe.
/// </summary>
/// <param name="Image">The image file.</param>
/// <param name="Restrictions">What the image demands of every provider which sees it, e.g., from the chat which asks and from the data source which holds the image.</param>
public sealed record ImageDescriptionRequest(FileAttachmentImage Image, ChatRestrictions Restrictions);