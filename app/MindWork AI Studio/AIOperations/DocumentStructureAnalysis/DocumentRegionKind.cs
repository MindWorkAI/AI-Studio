namespace AIStudio.AIOperations.DocumentStructureAnalysis;

/// <summary>
/// How a part of the body of a document template takes the content to export.
/// </summary>
public enum DocumentRegionKind
{
    /// <summary>
    /// The content runs through the part as it comes, e.g., the chapters of a report.
    /// </summary>
    FLOW,

    /// <summary>
    /// The part runs in columns whose entries belong together row by row, e.g., the items of minutes with their notes beside them.
    /// </summary>
    ALIGNED_COLUMNS,
}