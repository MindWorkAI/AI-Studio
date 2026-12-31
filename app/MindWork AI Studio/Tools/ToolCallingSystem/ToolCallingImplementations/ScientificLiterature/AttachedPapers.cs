namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// Whether AI Studio attaches a paper which the AI read to the question of the chat, see WebDocumentAttacher.
/// </summary>
/// <remarks>
/// Stored and configured by name, so a member must never be renamed: an organization addresses these in its configuration,
/// and a user has one of them saved.
/// </remarks>
internal enum AttachedPapers
{
    /// <summary>
    /// Attach no papers: the AI reads them part by part, for the running answer only.
    /// </summary>
    OFF,

    /// <summary>
    /// Attach a paper whose whole text fits the room left in the context window of the model.
    /// </summary>
    ON,
}