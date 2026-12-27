namespace AIStudio.Chat;

/// <summary>
/// What a request does with the images attached to a message.
/// </summary>
public enum ImageDelivery
{
    /// <summary>
    /// Nobody decided yet, so no image leaves AI Studio, see AttachedImageService.
    /// </summary>
    NOT_PREPARED = 0,

    /// <summary>
    /// The model gets a text about each image, which the filter against prompt injections checked.
    /// </summary>
    DESCRIBED,

    /// <summary>
    /// The model gets the images themselves, which no filter checks.
    /// </summary>
    NATIVE,

    /// <summary>
    /// The model gets neither the images nor a text about them, and learns that.
    /// </summary>
    LEFT_OUT,
}