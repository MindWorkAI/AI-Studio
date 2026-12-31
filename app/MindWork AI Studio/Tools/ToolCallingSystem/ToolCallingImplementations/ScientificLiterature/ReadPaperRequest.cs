using AIStudio.Tools.FileReading;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// What a model wants to read of a paper.
/// </summary>
/// <param name="Paper">The paper.</param>
/// <param name="Part">Where to start and where to end. Without an end, a call reads as far as one part reaches.</param>
/// <param name="Phrases">The phrases to find in the paper instead of reading it, or none.</param>
internal sealed record ReadPaperRequest(PaperReference Paper, FilePartRequest Part, IReadOnlyList<string> Phrases)
{
    /// <summary>
    /// Whether the call starts at the beginning of the paper.
    /// </summary>
    public bool StartsAtTheBeginning => this.Part is { From: null or 1, SkipCharacters: 0 };

    /// <summary>
    /// Whether the call names only the paper and no part of it, so that the model has yet to learn what the paper holds.
    /// </summary>
    public bool NamesNoPart => this.Part is { From: null, To: null, SkipCharacters: 0 };
}