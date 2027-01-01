namespace AIStudio.Agents.Sessions;

/// <summary>
/// What came of loading a stored session of the agent team.
/// </summary>
public enum AgentSessionLoadStatus
{
    /// <summary>
    /// There is no such session, e.g., because it was deleted meanwhile. Files of it may still be there.
    /// </summary>
    NOT_FOUND = 0,

    /// <summary>
    /// The session was loaded. It may still be one which only a newer version may change, see AgentSession.IsReadOnly.
    /// </summary>
    LOADED,

    /// <summary>
    /// The session is there, but its file is damaged or cannot be opened.
    /// </summary>
    UNREADABLE,

    /// <summary>
    /// A newer version of AI Studio stored the session in a way which this one cannot read.
    /// </summary>
    NEEDS_NEWER_VERSION,
}