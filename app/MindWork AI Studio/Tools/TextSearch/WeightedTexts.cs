namespace AIStudio.Tools.TextSearch;

/// <summary>
/// Texts of an entry, and how much a word found in them counts.
/// </summary>
/// <param name="Weight">How much a word counts here, compared with the other texts of the entry.</param>
/// <param name="Texts">The texts, in any language.</param>
public sealed record WeightedTexts(double Weight, IReadOnlyList<string> Texts);