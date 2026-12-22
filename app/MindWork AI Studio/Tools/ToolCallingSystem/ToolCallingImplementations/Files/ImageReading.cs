namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// Whether the Files tools may read images.
/// </summary>
/// <remarks>
/// Stored and configured by name, so a member must never be renamed: an organization addresses these in its
/// configuration, and a user has one of them saved. The numbers behind the names are not persisted anywhere.<br/><br/>
///
/// The filter against prompt injections reads text only. An image therefore never reaches the model of the chat: another
/// model describes it, and the filter checks the description, see ImageDescriptionService. That model still sees the
/// image unchecked, so an image which somebody prepared may mislead it. Who does not want to take that risk switches
/// reading images off; an organization does so for everybody.
/// </remarks>
public enum ImageReading
{
    /// <summary>
    /// The tools read no images.
    /// </summary>
    OFF,

    /// <summary>
    /// The tools read images through their descriptions. This is the default.
    /// </summary>
    ON,
}