namespace AIStudio.Chat;

/// <summary>
/// What a request does with the images attached to a message, as AttachedImageService decided right before it.
/// </summary>
/// <param name="Delivery">Whether the model gets texts about the images, the images themselves, or neither.</param>
/// <param name="FirstNumber">The number of the first image. The numbers count on through the whole chat, so each one names one image.</param>
/// <param name="Texts">What the model gets about each image, by the path of its file. An image whose description failed is missing.</param>
public sealed record PreparedImages(ImageDelivery Delivery, int FirstNumber, IReadOnlyDictionary<string, AttachedImageText> Texts)
{
    /// <summary>
    /// The state of a message which nobody prepared for a request.
    /// </summary>
    public static readonly PreparedImages NOT_PREPARED = Without(ImageDelivery.NOT_PREPARED, 1);

    /// <summary>
    /// Whether the model gets every one of the images, or a text about it.
    /// </summary>
    /// <param name="images">The images attached to the message.</param>
    public bool ReachesTheAI(IEnumerable<FileAttachment> images) => this.Delivery switch
    {
        ImageDelivery.NATIVE => true,
        ImageDelivery.DESCRIBED => images.All(image => this.Texts.ContainsKey(image.FilePath)),
        _ => false,
    };

    /// <summary>
    /// The state of a message whose only image was described before the request.
    /// </summary>
    /// <param name="filePath">The path of the image.</param>
    /// <param name="text">What the model gets about it.</param>
    public static PreparedImages Described(string filePath, AttachedImageText text) => new(ImageDelivery.DESCRIBED, 1, new Dictionary<string, AttachedImageText>(StringComparer.Ordinal) { [filePath] = text });

    /// <summary>
    /// A state without any text about the images.
    /// </summary>
    /// <param name="delivery">What happens to the images.</param>
    /// <param name="firstNumber">The number of the first image.</param>
    public static PreparedImages Without(ImageDelivery delivery, int firstNumber) => new(delivery, firstNumber, new Dictionary<string, AttachedImageText>());
}