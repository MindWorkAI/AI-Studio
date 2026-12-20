using AIStudio.AIOperations.DocumentStructureAnalysis;

namespace AIStudio.Tools.DocumentTemplateFilling;

/// <summary>
/// The analysis of one Word template file, as AI Studio keeps it in the data folder.
/// </summary>
/// <remarks>
/// The file of an analysis is named after the SHA-256 of the template file, so a changed template gets an analysis
/// of its own. The fingerprints of the slots tell whether the analysis still fits the outline AI Studio reads from
/// the file, e.g., after an update which reads templates in another way.
/// </remarks>
public sealed record DocumentTemplateAnalysis
{
    /// <summary>
    /// The version of the outline the analysis was made for, see WordTemplateOutline.VERSION.
    /// </summary>
    public int Version { get; set; }

    /// <summary>
    /// When an export used the analysis last. AI Studio removes analyses which nobody used for a long time.
    /// </summary>
    public DateTimeOffset LastUsed { get; set; }

    /// <summary>
    /// The fingerprint of each slot of the outline, by the ID of the slot.
    /// </summary>
    public Dictionary<string, string> Fingerprints { get; set; } = [];

    /// <summary>
    /// What the places and parts of the template mean.
    /// </summary>
    public DocumentStructure Structure { get; set; } = new();
}