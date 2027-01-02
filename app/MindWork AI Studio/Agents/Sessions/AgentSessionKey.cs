namespace AIStudio.Agents.Sessions;

/// <summary>
/// Names one session of the agent team.
/// </summary>
/// <param name="WorkspaceId">The ID of its workspace.</param>
/// <param name="SessionId">The ID of the session.</param>
public readonly record struct AgentSessionKey(Guid WorkspaceId, Guid SessionId);