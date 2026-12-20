namespace AIStudio.AIOperations.DocumentStructureAnalysis;

/// <summary>
/// What a model writes when it analyzes the outline of a Word template.
/// </summary>
/// <remarks>
/// Every value may be missing from the answer, a list may hold null, and the kinds stay text, so that
/// DocumentStructureAnalysisOperation.ReadAnswer can tell the model what it got wrong instead of failing on the first
/// unknown word.
/// </remarks>
public sealed record DocumentStructureAnswer
{
    public string? DocumentKind { get; set; }

    public string? Language { get; set; }

    public List<DocumentSlotAnswer?>? Slots { get; set; }

    public List<DocumentRegionAnswer?>? Regions { get; set; }
}