namespace AIStudio.Agents.Harnesses;

/// <summary>
/// Checks the description of an agent team, before anybody can choose it.
/// </summary>
public static class AgentHarnessValidator
{
    /// <summary>
    /// Checks a team with its roles and its flow.
    /// </summary>
    /// <param name="definition">The team.</param>
    /// <returns>Everything which is wrong with it. Empty for a sound team.</returns>
    public static IReadOnlyList<AgentHarnessIssue> Validate(AgentHarnessDefinition definition) =>
    [
        ..CheckTeam(definition),
        ..definition.Roles.SelectMany(CheckRole),
        ..AgentFlowValidator.Validate(definition.Flow, [..definition.Roles.Select(role => role.Id)]),
    ];

    private static IEnumerable<AgentHarnessIssue> CheckTeam(AgentHarnessDefinition definition)
    {
        if (!AgentHarnessIds.IsValid(definition.Id))
            yield return new(AgentHarnessIssueKind.INVALID_HARNESS_ID, definition.Id);

        if (string.IsNullOrWhiteSpace(definition.Name) || string.IsNullOrWhiteSpace(definition.Description))
            yield return new(AgentHarnessIssueKind.MISSING_NAME);

        if (definition.Roles.Count is 0)
            yield return new(AgentHarnessIssueKind.NO_ROLE);

        foreach (var roleId in definition.Roles.GroupBy(role => role.Id, StringComparer.Ordinal).Where(group => group.Skip(1).Any()).Select(group => group.Key))
            yield return new(AgentHarnessIssueKind.DUPLICATE_ROLE_ID, roleId);
    }

    private static IEnumerable<AgentHarnessIssue> CheckRole(AgentRoleDefinition role)
    {
        if (!AgentHarnessIds.IsValid(role.Id))
            yield return new(AgentHarnessIssueKind.INVALID_ROLE_ID, role.Id);

        if (string.IsNullOrWhiteSpace(role.Name) || string.IsNullOrWhiteSpace(role.Description) || string.IsNullOrWhiteSpace(role.Purpose) || string.IsNullOrWhiteSpace(role.SystemPrompt))
            yield return new(AgentHarnessIssueKind.INCOMPLETE_ROLE, role.Id);

        // A collection is none of them either, so a role can only name single tools:
        foreach (var toolId in role.ToolIds.Where(toolId => !AgentToolCatalog.RIGHTS_BY_TOOL_ID.ContainsKey(toolId)))
            yield return new(AgentHarnessIssueKind.TOOL_NOT_FOR_AGENTS, toolId);

        if (role.RequiresAnyOf.Except(role.ToolIds, StringComparer.Ordinal).Any())
            yield return new(AgentHarnessIssueKind.REQUIRED_TOOL_MISSING, role.Id);

        if (role.Limits is { MaximumToolCalls: < 1 } or { MaximumToolResultCharacters: < 1 } or { MaximumTokens: < 1 })
            yield return new(AgentHarnessIssueKind.INVALID_LIMIT, role.Id);
    }
}