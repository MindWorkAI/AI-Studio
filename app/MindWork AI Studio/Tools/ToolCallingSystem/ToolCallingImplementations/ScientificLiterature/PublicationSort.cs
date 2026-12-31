namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// Which publications a search lists first.
/// </summary>
internal enum PublicationSort
{
    /// <summary>
    /// Those which match the query best, as the database judges it.
    /// </summary>
    RELEVANCE,

    /// <summary>
    /// The newest ones.
    /// </summary>
    NEWEST,
}