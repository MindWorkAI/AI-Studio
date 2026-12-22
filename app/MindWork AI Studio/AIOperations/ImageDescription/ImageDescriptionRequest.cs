using AIStudio.Chat;

namespace AIStudio.AIOperations.ImageDescription;

/// <summary>
/// An image for a model to describe.
/// </summary>
/// <param name="Image">The image file.</param>
/// <param name="Question">What somebody wants to know about the image besides its description; empty for nothing in particular.</param>
/// <param name="Restrictions">What the image and the question demand of every provider which sees them, e.g., from the chat which asks and from the data source which holds the image.</param>
public sealed record ImageDescriptionRequest(FileAttachmentImage Image, string Question, ChatRestrictions Restrictions);