using AIStudio.Tools.PluginSystem;

namespace AIStudio.Agents.Harnesses;

/// <summary>
/// What an agent team could do right now, with the tools which exist, are switched on, and are set up.
/// </summary>
/// <remarks>
/// This is what the user gets to see before they start the team, and what a session starts with: a role without its tools
/// is missing in the flow, and a right the organization took away is missing at its role.<br/><br/>
///
/// It says nothing about the providers. Whether the model of a role can call tools and is trusted enough for what the role
/// reads depends on the provider the session uses for it.
/// </remarks>
public sealed class AgentTeamReadiness
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(AgentTeamReadiness).Namespace, nameof(AgentTeamReadiness));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(AgentTeamReadiness).Namespace, nameof(AgentTeamReadiness));

    private AgentTeamReadiness(AgentHarnessDefinition definition, IReadOnlyList<AgentRoleReadiness> roles, AgentFlow flow, string? blockReason)
    {
        this.Definition = definition;
        this.Roles = roles;
        this.Flow = flow;
        this.BlockReason = blockReason;
    }

    /// <summary>
    /// The team as it describes itself.
    /// </summary>
    public AgentHarnessDefinition Definition { get; }

    /// <summary>
    /// Every role of the team, those which cannot work included.
    /// </summary>
    public IReadOnlyList<AgentRoleReadiness> Roles { get; }

    /// <summary>
    /// The flow without the roles which cannot work.
    /// </summary>
    public AgentFlow Flow { get; }

    /// <summary>
    /// Why the team cannot work at all, in the language of the app, or null when it can.
    /// </summary>
    public string? BlockReason { get; }

    /// <summary>
    /// Whether the team can work.
    /// </summary>
    public bool CanWork => this.BlockReason is null;

    /// <summary>
    /// Works out what a team could do.
    /// </summary>
    /// <param name="definition">The team.</param>
    /// <param name="areToolsEnabled">Whether the organization lets AI Studio use tools at all.</param>
    /// <param name="availableToolIds">The IDs of all tools which exist, are switched on, and are set up right now.</param>
    public static AgentTeamReadiness Of(AgentHarnessDefinition definition, bool areToolsEnabled, IReadOnlySet<string> availableToolIds)
    {
        var roles = definition.Roles.Select(role => RoleOf(role, areToolsEnabled, availableToolIds)).ToList();
        var missingRoles = roles.Where(role => !role.CanWork).Select(role => role.Role).ToList();
        var flow = definition.Flow.Without(missingRoles.Select(role => role.Id).ToHashSet(StringComparer.Ordinal));
        return new(definition, roles, flow, BlockReasonOf(definition, areToolsEnabled, missingRoles, flow));
    }

    private static AgentRoleReadiness RoleOf(AgentRoleDefinition role, bool areToolsEnabled, IReadOnlySet<string> availableToolIds)
    {
        var toolIds = areToolsEnabled ? role.ToolIds.Where(availableToolIds.Contains).ToList() : [];
        return new(role, toolIds, role.RequiresAnyOf.Count is 0 || role.RequiresAnyOf.Any(toolId => toolIds.Contains(toolId, StringComparer.Ordinal)));
    }

    private static string? BlockReasonOf(AgentHarnessDefinition definition, bool areToolsEnabled, IReadOnlyList<AgentRoleDefinition> missingRoles, AgentFlow flow)
    {
        // Even handing in a report takes a tool:
        if (!areToolsEnabled)
            return TA("Your organization has switched tools off. Therefore, no agent team can work.");

        if (missingRoles.Count is 0 || AgentFlowValidator.Validate(flow, [..definition.Roles.Except(missingRoles).Select(role => role.Id)]).Count is 0)
            return null;

        return string.Format(TB("The team \"{0}\" cannot work right now, because every tool is missing which these roles need: {1}"), definition.Name, string.Join(", ", missingRoles.Select(role => role.Name)));
    }
}