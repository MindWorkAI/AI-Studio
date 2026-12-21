namespace AIStudio.AIOperations.DocumentStructureAnalysis;

/// <summary>
/// The result of analyzing a Word template.
/// </summary>
/// <param name="IsAnswered">Whether the model gave a usable answer.</param>
/// <param name="Reason">Why the model gave no usable answer; empty when it gave one.</param>
/// <param name="Structure">What the places and parts of the template mean; null unless IsAnswered is true.</param>
public sealed record DocumentStructureAnalysisResult(bool IsAnswered, string Reason, DocumentStructure? Structure)
{
    /// <summary>
    /// An analysis without a usable answer, e.g., because the model gave none or its JSON did not fit the outline.
    /// </summary>
    /// <param name="reason">Why there is no usable answer.</param>
    /// <returns>The result, with IsAnswered being false.</returns>
    public static DocumentStructureAnalysisResult NotAnswered(string reason) => new(false, reason, null);
}