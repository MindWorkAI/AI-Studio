using AIStudio.AIOperations.ImageDescription;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// What a result of Read Image keeps of a description, see ImageDescriptionText.KeepWithin.
/// </summary>
/// <param name="Image">The description, shortened to what fits.</param>
/// <param name="CharacterCount">How many characters its texts have together.</param>
/// <param name="Issues">What was left out, for the model; empty when nothing was.</param>
internal sealed record KeptImageDescription(DescribedImage Image, int CharacterCount, IReadOnlyList<string> Issues);