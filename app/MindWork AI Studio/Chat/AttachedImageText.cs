namespace AIStudio.Chat;

/// <summary>
/// What the model gets about an attached image instead of the image itself.
/// </summary>
/// <remarks>
/// Both texts stay apart: whoever looked at the image for the answer read the message of the user as well, so a web
/// address in an answer never counts as given to the model, see ContentText.RuntimeAttachmentWebAddresses.
/// </remarks>
/// <param name="Description">What the image shows, after the filter against prompt injections.</param>
/// <param name="Answer">What the image contributes to the message, after the filter as well; empty when nobody asked.</param>
public sealed record AttachedImageText(string Description, string Answer);