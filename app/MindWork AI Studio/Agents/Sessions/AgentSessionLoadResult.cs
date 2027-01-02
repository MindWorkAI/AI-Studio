namespace AIStudio.Agents.Sessions;

/// <summary>
/// A stored session of the agent team, or the reason why it could not be loaded.
/// </summary>
/// <param name="Key">Which session it is. With it, the user can delete also a session which nobody can read.</param>
/// <param name="Status">What came of loading the session.</param>
/// <param name="Session">The session, or null unless it was loaded.</param>
public readonly record struct AgentSessionLoadResult(AgentSessionKey Key, AgentSessionLoadStatus Status, AgentSession? Session = null);