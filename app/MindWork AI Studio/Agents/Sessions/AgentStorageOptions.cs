namespace AIStudio.Agents.Sessions;

/// <summary>
/// Overrides where the agent team stores its sessions, for tests.
/// </summary>
public sealed class AgentStorageOptions
{
    /// <summary>
    /// The folder in which the folder agentWorkspaces is created.
    /// </summary>
    public string? DataDirectory { get; init; }
}