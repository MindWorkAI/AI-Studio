using AIStudio.Chat;

namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// What happens to the images attached to a chat, before any of them is touched.
/// </summary>
/// <param name="Delivery">Whether the model gets texts about the images, the images themselves, or neither.</param>
/// <param name="Issue">Why it gets neither; NONE otherwise.</param>
/// <param name="DescribingProvider">The provider which describes the images; Provider.NONE unless they are described.</param>
public sealed record AttachedImageCheck(ImageDelivery Delivery, AttachedImageIssue Issue, AIStudio.Settings.Provider DescribingProvider)
{
    /// <summary>
    /// Whether the AI learns something about the images.
    /// </summary>
    public bool ReachesTheAI => this.Issue is AttachedImageIssue.NONE;

    /// <summary>
    /// Whether the AI still gets the texts which the chat kept about its images. Without a model which describes further
    /// images, it gets those of the earlier ones all the same.
    /// </summary>
    public bool KeptTextsReachTheAI => this.Delivery is ImageDelivery.DESCRIBED || this.Issue is AttachedImageIssue.NO_DESCRIBING_MODEL;

    /// <summary>
    /// The model gets neither the images nor a text about them.
    /// </summary>
    /// <param name="issue">Why.</param>
    public static AttachedImageCheck LeftOut(AttachedImageIssue issue) => new(ImageDelivery.LEFT_OUT, issue, Settings.Provider.NONE);
}