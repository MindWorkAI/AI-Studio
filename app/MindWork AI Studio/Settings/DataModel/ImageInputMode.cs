namespace AIStudio.Settings.DataModel;

/// <summary>
/// How the model of a chat or an assistant gets an image.
/// </summary>
/// <remarks>
/// Stored and configured by name, so a member must never be renamed: an organization addresses these in its
/// configuration, and a user has one of them saved. The numbers behind the names are not persisted anywhere.<br/><br/>
///
/// The filter against prompt injections reads text only. An instruction hidden in an image would therefore reach a
/// model which has tools and a conversation. So by default, another model turns the image into words, see
/// ImageDescriptionService, and the filter checks these words. That model still sees the image unchecked, and an image
/// which somebody prepared may mislead it. Who does not want to take that risk lets the AI get no images.
/// </remarks>
public enum ImageInputMode
{
    /// <summary>
    /// A model describes each image in words, and the AI gets only the filtered words. This is the default.
    /// </summary>
    DESCRIBE,

    /// <summary>
    /// The AI gets no images, and no descriptions of them either.
    /// </summary>
    DISABLED,

    /// <summary>
    /// The model of the chat gets each attached image itself, unfiltered. An image which a tool reads still comes as a
    /// description, since not every provider takes an image in the result of a tool.
    /// </summary>
    NATIVE,
}