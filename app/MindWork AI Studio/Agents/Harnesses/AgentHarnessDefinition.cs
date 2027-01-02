namespace AIStudio.Agents.Harnesses;

/// <summary>
/// What an agent team is: its roles, and how they work together.
/// </summary>
/// <remarks>
/// The team states nothing about what its roles may do with the data of the user. AI Studio takes that from the tools
/// the roles really have, see AgentToolCatalog, and shows it next to the flow.
/// </remarks>
public sealed class AgentHarnessDefinition
{
    /// <summary>
    /// The ID of the team, e.g., business_team. Sessions and settings keep it, so it never changes.
    /// </summary>
    public required AgentHarnessId Id { get; init; }

    /// <summary>
    /// The name of the team, in the language of the app.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// What the team is good for, in the language of the app.
    /// </summary>
    public required string Description { get; init; }

    /// <summary>
    /// The icon of the team, an entry of AppIcons.
    /// </summary>
    public required string Icon { get; init; }

    /// <summary>
    /// The roles of the team. One is enough.
    /// </summary>
    public required IReadOnlyList<AgentRoleDefinition> Roles { get; init; }

    /// <summary>
    /// How the roles work together.
    /// </summary>
    public required AgentFlow Flow { get; init; }

    /// <summary>
    /// Finds a role of the team.
    /// </summary>
    /// <param name="roleId">The ID of the role.</param>
    /// <returns>The role, or null when the team has none with this ID.</returns>
    public AgentRoleDefinition? FindRole(AgentRoleId roleId) => this.Roles.FirstOrDefault(role => role.Id == roleId);
}