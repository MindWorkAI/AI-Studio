using AIStudio.Chat;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// What happens to the images attached to a chat, before any of them is touched.
/// </summary>
/// <param name="Delivery">Whether the model gets texts about the images, the images themselves, or neither.</param>
/// <param name="Issue">Why it gets neither; NONE otherwise.</param>
/// <param name="DescribingProvider">The provider which describes the images; Provider.NONE unless they are described.</param>
public sealed record AttachedImageCheck(ImageDelivery Delivery, AttachedImageIssue Issue, AIStudio.Settings.Provider DescribingProvider)
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(AttachedImageCheck).Namespace, nameof(AttachedImageCheck));

    /// <summary>
    /// Whether the notice leaves out which model describes the images.
    /// </summary>
    /// <remarks>
    /// Often, the model of the chat describes them itself, so the notice would name it where nobody may know it, see
    /// IProvider.HidesIdentity.
    /// </remarks>
    public bool HidesDescribingModel { get; init; }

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
    /// Tells the user, next to an attached image, what the AI gets of it.
    /// </summary>
    public string Notice => this.Delivery switch
    {
        ImageDelivery.DESCRIBED when this.HidesDescribingModel => TB("The AI gets a description of this image, not the image itself."),
        ImageDelivery.DESCRIBED => string.Format(TB("The AI gets a description of this image, not the image itself. The model '{0}' of the provider '{1}' describes it."), this.DescribingProvider.Model, this.DescribingProvider.InstanceName),
        ImageDelivery.NATIVE => TB("The AI gets the image itself, which the protection against prompt injections does not check."),
        _ => TB("The AI gets neither this image nor a description of it."),
    };

    /// <summary>
    /// The model gets neither the images nor a text about them.
    /// </summary>
    /// <param name="issue">Why.</param>
    public static AttachedImageCheck LeftOut(AttachedImageIssue issue) => new(ImageDelivery.LEFT_OUT, issue, Settings.Provider.NONE);
}