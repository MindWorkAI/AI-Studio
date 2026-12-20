namespace AIStudio.AIOperations.DocumentStructureAnalysis;

/// <summary>
/// What a place of a document template is for.
/// </summary>
public enum DocumentSlotRole
{
    /// <summary>
    /// A value which differs from document to document, e.g., the date or the recipient of a letter. An export fills it.
    /// </summary>
    VALUE,

    /// <summary>
    /// Text which stays the same in every document, e.g., a label or the name of the organization. An export leaves it.
    /// </summary>
    FIXED,

    /// <summary>
    /// Text which only shows how to use the template, e.g., an instruction to the writer. It belongs to no value.
    /// </summary>
    SAMPLE,
}