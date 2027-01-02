using AIStudio.Tools.ToolCallingSystem;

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
        ..definition.Roles.SelectMany(role => CheckControlTools(role, definition.Flow)),
        ..AgentFlowValidator.Validate(definition.Flow, [..definition.Roles.Select(role => role.Id)]),
    ];

    private static IEnumerable<AgentHarnessIssue> CheckTeam(AgentHarnessDefinition definition)
    {
        if (!AgentTextIds.IsValid(definition.Id.Value))
            yield return new(AgentHarnessIssueKind.INVALID_HARNESS_ID, definition.Id.Value);

        if (string.IsNullOrWhiteSpace(definition.Name) || string.IsNullOrWhiteSpace(definition.Description))
            yield return new(AgentHarnessIssueKind.MISSING_NAME);

        if (definition.Roles.Count is 0)
            yield return new(AgentHarnessIssueKind.NO_ROLE);

        foreach (var roleId in definition.Roles.GroupBy(role => role.Id).Where(group => group.Skip(1).Any()).Select(group => group.Key))
            yield return new(AgentHarnessIssueKind.DUPLICATE_ROLE_ID, roleId.Value);
    }

    private static IEnumerable<AgentHarnessIssue> CheckRole(AgentRoleDefinition role)
    {
        if (!AgentTextIds.IsValid(role.Id.Value))
            yield return new(AgentHarnessIssueKind.INVALID_ROLE_ID, role.Id.Value);

        if (string.IsNullOrWhiteSpace(role.Name) || string.IsNullOrWhiteSpace(role.Description) || string.IsNullOrWhiteSpace(role.Purpose) || string.IsNullOrWhiteSpace(role.SystemPrompt))
            yield return new(AgentHarnessIssueKind.INCOMPLETE_ROLE, role.Id.Value);

        // A collection is none of them either, so a role can only name single tools:
        foreach (var toolId in role.ToolIds.Where(toolId => !AgentToolCatalog.RIGHTS_BY_TOOL_ID.ContainsKey(toolId)))
            yield return new(AgentHarnessIssueKind.TOOL_NOT_FOR_AGENTS, toolId);

        if (role.RequiresAnyOf.Except(role.ToolIds, StringComparer.Ordinal).Any())
            yield return new(AgentHarnessIssueKind.REQUIRED_TOOL_MISSING, role.Id.Value);

        if (role.Limits is { MaximumToolCalls: < 1 } or { MaximumToolResultCharacters: < 1 } or { MaximumTokens: < 1 })
            yield return new(AgentHarnessIssueKind.INVALID_LIMIT, role.Id.Value);
    }

    /// <summary>
    /// Checks that a role can do what the flow says about it, and nothing more.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <param name="flow">The flow of its team.</param>
    private static IEnumerable<AgentHarnessIssue> CheckControlTools(AgentRoleDefinition role, AgentFlow flow)
    {
        foreach (var toolId in role.ControlToolIds.Where(toolId => !AgentControlTools.TOOL_IDS.Contains(toolId)))
            yield return new(AgentHarnessIssueKind.UNKNOWN_CONTROL_TOOL, toolId);

        // Only a report says how a decision turned out:
        var endingToolIds = role.ControlToolIds.Where(AgentControlTools.ENDING_TOOL_IDS.Contains);
        if (!endingToolIds.Any(toolId => toolId is ToolSelectionRules.SUBMIT_REPORT_TOOL_ID || !flow.IsDecidedBy(role.Id)))
            yield return new(AgentHarnessIssueKind.NO_ENDING_TOOL, role.Id.Value);

        var delegates = flow.GetRolesToDelegateTo(role.Id).Count > 0;
        var hasDelegationTool = role.ControlToolIds.Contains(ToolSelectionRules.DELEGATE_TASKS_TOOL_ID, StringComparer.Ordinal);
        if (delegates && !hasDelegationTool)
            yield return new(AgentHarnessIssueKind.DELEGATION_TOOL_MISSING, role.Id.Value);

        if (hasDelegationTool && !delegates)
            yield return new(AgentHarnessIssueKind.DELEGATION_TOOL_UNUSED, role.Id.Value);
    }
}