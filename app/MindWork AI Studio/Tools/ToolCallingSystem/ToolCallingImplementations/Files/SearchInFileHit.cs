namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// A place in a file where a search found one of its phrases, or several close together, see FileSearchCollector.
/// </summary>
/// <param name="Unit">The line, page, slide, or row of the hit, or null in a file without units, such as a web page.</param>
/// <param name="Sheet">The sheet of a row, by the name the facts about the file give it, or null for any other unit.</param>
/// <param name="Start">Where the excerpt starts, in characters from the start of the unit, or of the file without units.</param>
/// <param name="End">Where the last match of the hit ends, counted as Start.</param>
/// <param name="Excerpt">The text around the hit, with an ellipsis where it is cut.</param>
/// <param name="PhraseIndexes">The phrases the hit holds, by their position among the phrases searched for.</param>
internal sealed record SearchInFileHit(int? Unit, string? Sheet, int Start, int End, string Excerpt, IReadOnlyList<int> PhraseIndexes);