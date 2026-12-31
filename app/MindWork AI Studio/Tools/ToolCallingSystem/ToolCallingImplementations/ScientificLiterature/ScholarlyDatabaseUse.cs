namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// Whether the AI uses a database of scientific literature.
/// </summary>
/// <remarks>
/// Stored and configured by name, so a member must never be renamed: an organization addresses these in its configuration,
/// and a user has one of them saved.
/// </remarks>
internal enum ScholarlyDatabaseUse
{
    /// <summary>
    /// The tools never ask the database.
    /// </summary>
    OFF,

    /// <summary>
    /// The tools ask the database.
    /// </summary>
    ON,
}