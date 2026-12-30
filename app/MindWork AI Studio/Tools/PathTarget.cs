namespace AIStudio.Tools;

/// <summary>
/// What lies at a path on this computer.
/// </summary>
public enum PathTarget
{
    /// <summary>
    /// Nobody asked yet, or the answer is still on its way.
    /// </summary>
    UNKNOWN,

    FILE,

    FOLDER,

    /// <summary>
    /// Nothing is there, but the folder it would lie in is.
    /// </summary>
    MISSING_IN_FOLDER,

    /// <summary>
    /// Nothing is there, and neither is the folder it would lie in.
    /// </summary>
    MISSING,
}