namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// A part of a service which a test checks on its own, since another server may answer for it.
/// </summary>
/// <remarks>
/// Never rename a member: the settings keep the parts of the last test by their names.
/// </remarks>
public enum ToolBackendPart
{
    /// <summary>
    /// A part which this version does not know, since a newer one tested it.
    /// </summary>
    UNKNOWN,

    /// <summary>
    /// The search.
    /// </summary>
    SEARCH,

    /// <summary>
    /// The full texts of what a search finds.
    /// </summary>
    FULL_TEXTS,
}