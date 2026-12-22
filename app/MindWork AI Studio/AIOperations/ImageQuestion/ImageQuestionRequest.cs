using AIStudio.Chat;

namespace AIStudio.AIOperations.ImageQuestion;

/// <summary>
/// A question about an image for a model to answer.
/// </summary>
/// <param name="Image">The image file.</param>
/// <param name="Question">What somebody wants to know about the image.</param>
/// <param name="Restrictions">What the image and the question demand of every provider which sees them, e.g., from the chat which asks and from the data source which holds the image.</param>
public sealed record ImageQuestionRequest(FileAttachmentImage Image, string Question, ChatRestrictions Restrictions);