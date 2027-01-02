using AIStudio.Agents.Harnesses;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Agents.Harnesses;

/// <summary>
/// Agent teams for tests, described as briefly as possible.
/// </summary>
internal static class TestTeams
{
    internal const string TASK = "task";
    internal const string RESULT = "result";

    /// <summary>
    /// The ID of every team made here.
    /// </summary>
    internal static readonly AgentHarnessId TEST_TEAM = new("test_team");

    internal static AgentFlowStation Task() => new() { Id = new(TASK), Kind = AgentFlowStationKind.TASK, Name = "Task" };

    internal static AgentFlowStation Result(string id = RESULT) => new() { Id = new(id), Kind = AgentFlowStationKind.RESULT, Name = "Result" };

    internal static AgentFlowStation Decision(string id) => new() { Id = new(id), Kind = AgentFlowStationKind.USER_DECISION, Name = id };

    /// <summary>
    /// A station of roles; without any, the one role with the ID of the station works there.
    /// </summary>
    internal static AgentFlowStation Station(string id, params string[] roleIds) => new() { Id = new(id), Kind = AgentFlowStationKind.ROLES, Name = id, RoleIds = roleIds.Length is 0 ? [new(id)] : [..roleIds.Select(roleId => new AgentRoleId(roleId))] };

    internal static AgentFlowStation Required(string id) => new() { Id = new(id), Kind = AgentFlowStationKind.ROLES, Name = id, RoleIds = [new(id)], IsRequired = true };

    internal static AgentFlowHandover Next(string from, string to, AgentFlowOutcome outcome = AgentFlowOutcome.DONE, int? maximumTimes = null) => new() { From = new(from), To = new(to), Kind = AgentFlowHandoverKind.NEXT, Outcome = outcome, MaximumTimes = maximumTimes };

    internal static AgentFlowHandover Delegation(string from, string to) => new() { From = new(from), To = new(to), Kind = AgentFlowHandoverKind.DELEGATION };

    /// <summary>
    /// A flow of every kind of station and handover: a plan which the user approves, work side by side, and a review.
    /// </summary>
    internal static AgentFlow FullFlow() => new()
    {
        Stations = [Task(), Station("plan"), Decision("approval"), Station("lead"), Station("work", "search", "compute"), Required("review"), Result()],
        Handovers =
        [
            Next(TASK, "plan"),
            Next("plan", "approval"),
            Next("approval", "plan", AgentFlowOutcome.NEEDS_CHANGES),
            Next("approval", "lead", AgentFlowOutcome.APPROVED),
            Delegation("lead", "work"),
            Next("lead", "review"),
            Next("review", "lead", AgentFlowOutcome.NEEDS_CHANGES, maximumTimes: 2),
            Next("review", RESULT, AgentFlowOutcome.APPROVED),
        ],
    };

    /// <summary>
    /// A role which hands in a report at its end, unless it is given other control tools.
    /// </summary>
    internal static AgentRoleDefinition Role(string id, IReadOnlyList<string>? toolIds = null, IReadOnlyList<string>? requiresAnyOf = null, params string[] controlToolIds) => new()
    {
        Id = new(id),
        Name = $"Name of {id}",
        Description = "What it does.",
        Icon = "icon",
        Purpose = "What it is there for.",
        SystemPrompt = "You are a test.",
        ToolIds = toolIds ?? [],
        RequiresAnyOf = requiresAnyOf ?? [],
        ControlToolIds = controlToolIds.Length is 0 ? [ToolSelectionRules.SUBMIT_REPORT_TOOL_ID] : controlToolIds,
        Limits = new(10, 1_000, null),
    };

    /// <summary>
    /// A team with the full flow, whose searching and computing roles need their tools.
    /// </summary>
    internal static AgentHarnessDefinition FullTeam() => Team(FullFlow(),
        Role("plan", [ToolSelectionRules.READ_FILE_TOOL_ID], controlToolIds: ToolSelectionRules.SUBMIT_PLAN_TOOL_ID),
        Role("lead", controlToolIds: [ToolSelectionRules.DELEGATE_TASKS_TOOL_ID, ToolSelectionRules.SUBMIT_REPORT_TOOL_ID]),
        Role("search", [ToolSelectionRules.WEB_SEARCH_TOOL_ID, ToolSelectionRules.READ_FILE_TOOL_ID], [ToolSelectionRules.WEB_SEARCH_TOOL_ID]),
        Role("compute", [ToolSelectionRules.CALCULATE_TOOL_ID], [ToolSelectionRules.CALCULATE_TOOL_ID]),
        Role("review", [ToolSelectionRules.READ_FILE_TOOL_ID], [ToolSelectionRules.READ_FILE_TOOL_ID]));

    internal static AgentHarnessDefinition Team(AgentFlow flow, params AgentRoleDefinition[] roles) => new()
    {
        Id = TEST_TEAM,
        Name = "Test team",
        Description = "A team for tests.",
        Icon = "icon",
        Roles = roles,
        Flow = flow,
    };

    /// <summary>
    /// The smallest team there is: one role, and nobody who plans, delegates, or reviews.
    /// </summary>
    internal static AgentHarnessDefinition SingleRoleTeam() => Team(new() { Stations = [Task(), Station("solo"), Result()], Handovers = [Next(TASK, "solo"), Next("solo", RESULT)] }, Role("solo"));
}