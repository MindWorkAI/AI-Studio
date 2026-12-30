namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

/// <summary>
/// A place in a file where a search found one of its phrases, or several close together, see RustService.SearchFileAsync.
/// </summary>
/// <param name="Unit">The line, page, slide, or row of the hit, or null in a file without units, such as a web page.</param>
/// <param name="Sheet">The sheet of a row, by the name the facts about the file give it, or null for any other unit.</param>
/// <param name="Start">Where the excerpt starts, in characters from the start of the unit, or of the file without units.</param>
/// <param name="End">Where the last match of the hit ends, counted as Start.</param>
/// <param name="Excerpt">The text around the hit, with an ellipsis where it is cut.</param>
/// <param name="PhraseIndexes">The phrases the hit holds, by their position among the phrases searched for.</param>
/// <param name="ResumeSkipCharacters">How many characters of its unit a search skips which goes on in front of the hit: up to the start of its excerpt, but past every match of the hit before in the same unit.</param>
internal sealed record FilePhraseHit(int? Unit, string? Sheet, int Start, int End, string Excerpt, IReadOnlyList<int> PhraseIndexes, int ResumeSkipCharacters);