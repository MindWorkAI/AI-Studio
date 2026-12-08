using AIStudio.Provider;
using AIStudio.Tools.Word;

namespace AIStudio.AIOperations.DocumentStructureAnalysis;

/// <summary>
/// The outline of a Word template, for a model to find out what its places and parts mean.
/// </summary>
/// <param name="Outline">The outline, with its texts already filtered for prompt injections.</param>
/// <param name="RequiredConfidence">The confidence level the caller requires of the provider, e.g., that of the content to export.</param>
public sealed record DocumentStructureAnalysisRequest(WordTemplateOutline Outline, ConfidenceLevel RequiredConfidence);