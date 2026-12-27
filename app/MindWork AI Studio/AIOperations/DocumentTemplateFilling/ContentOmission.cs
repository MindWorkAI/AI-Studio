namespace AIStudio.AIOperations.DocumentTemplateFilling;

/// <summary>
/// Why a block of the content does not go into a region or a slot of a Word template.
/// </summary>
public enum ContentOmission
{
    /// <summary>
    /// What the block says stands in a slot already, e.g., the subject of a letter; a check box says nothing a block could say.
    /// </summary>
    IN_SLOT,

    /// <summary>
    /// What the block says stands in the text which the model wrote into the cells of aligned columns already; only
    /// when the model may write blocks anew, since the text of a cell then takes the place of blocks.
    /// </summary>
    IN_COLUMNS,

    /// <summary>
    /// The block speaks to the user rather than belonging to the document, e.g., "Here is your letter:".
    /// </summary>
    REMARK_TO_USER,

    /// <summary>
    /// The block repeats what another block says.
    /// </summary>
    REPEATS_CONTENT,
}