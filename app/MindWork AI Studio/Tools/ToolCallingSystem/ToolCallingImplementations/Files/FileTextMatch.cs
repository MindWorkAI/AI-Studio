namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// Where a phrase was found in a text, see FileTextMatching.Find.
/// </summary>
/// <param name="Start">The first character of the match in the text.</param>
/// <param name="End">The character behind the match in the text.</param>
/// <param name="PhraseIndex">The phrase which matched, by its position among the phrases searched for.</param>
internal sealed record FileTextMatch(int Start, int End, int PhraseIndex);