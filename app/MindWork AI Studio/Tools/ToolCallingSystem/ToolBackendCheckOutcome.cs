namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What the test of one part of a service showed.
/// </summary>
/// <remarks>
/// Never rename a member: the settings keep the outcomes of the last test by their names. One which nobody knows must never
/// count as a passed test, so UNKNOWN comes first.
/// </remarks>
public enum ToolBackendCheckOutcome
{
    /// <summary>
    /// An outcome which this version does not know, since a newer one wrote it.
    /// </summary>
    UNKNOWN,

    /// <summary>
    /// The server answered as expected.
    /// </summary>
    AVAILABLE,

    /// <summary>
    /// There was no connection to the server.
    /// </summary>
    UNREACHABLE,

    /// <summary>
    /// The server took too long.
    /// </summary>
    TIMED_OUT,

    /// <summary>
    /// The server answered with an error, or in a way AI Studio does not understand.
    /// </summary>
    ERROR,
}