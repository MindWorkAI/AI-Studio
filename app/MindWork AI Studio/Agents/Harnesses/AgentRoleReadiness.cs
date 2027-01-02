namespace AIStudio.Agents.Harnesses;

/// <summary>
/// What a role of an agent team could do right now.
/// </summary>
/// <param name="Role">The role.</param>
/// <param name="ToolIds">Those of its tools which exist, are switched on, and are set up right now, in the order of the role.</param>
/// <param name="CanWork">Whether it has at least one of the tools it needs. Otherwise, the team works without the role.</param>
public sealed record AgentRoleReadiness(AgentRoleDefinition Role, IReadOnlyList<string> ToolIds, bool CanWork)
{
    /// <summary>
    /// What these tools let the role do with the data of the user.
    /// </summary>
    public AgentToolRights Rights => AgentToolCatalog.RightsOf(this.ToolIds);
}