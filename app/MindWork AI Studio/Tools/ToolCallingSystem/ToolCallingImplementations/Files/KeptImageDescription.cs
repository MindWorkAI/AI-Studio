using AIStudio.AIOperations.ImageDescription;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// What a result of Read Image keeps of a description and an answer, see ImageDescriptionText.KeepWithin.
/// </summary>
/// <param name="Image">The description, shortened to what fits.</param>
/// <param name="Answer">The answer to the question, shortened as well; empty when the model asked none.</param>
/// <param name="CharacterCount">How many characters the texts have together.</param>
/// <param name="Issues">What was left out and what is missing, for the model; empty when nothing is.</param>
internal sealed record KeptImageDescription(DescribedImage Image, string Answer, int CharacterCount, IReadOnlyList<string> Issues);