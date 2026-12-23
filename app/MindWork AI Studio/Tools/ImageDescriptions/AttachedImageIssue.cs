namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// Why no model gets the images attached to a message, nor a description of them.
/// </summary>
public enum AttachedImageIssue
{
    /// <summary>
    /// The images can be sent or described.
    /// </summary>
    NONE = 0,

    /// <summary>
    /// The app settings let the AI get no images, see DataApp.ImageInputMode.
    /// </summary>
    IMAGES_DISABLED,

    /// <summary>
    /// The app settings send the images themselves, but the selected model reads none.
    /// </summary>
    MODEL_READS_NO_IMAGES,

    /// <summary>
    /// No configured model both reads images and may see these ones.
    /// </summary>
    NO_DESCRIBING_MODEL,
}