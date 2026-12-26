namespace AIStudio.Provider.Perplexity;

/// <summary>
/// The delta text of a choice.
/// </summary>
/// <param name="Content">The content of the delta text. The last line of an answer, which says why it ended, often has none.</param>
public readonly record struct Delta(string? Content);