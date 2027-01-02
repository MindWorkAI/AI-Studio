using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Agents.Harnesses;

/// <summary>
/// One thing which is wrong with the description of an agent team.
/// </summary>
/// <param name="Kind">What is wrong.</param>
/// <param name="Subject">What it is about: the ID of a role, a station, or a tool, or both ends of a handover. Empty when it is about the team as a whole.</param>
public sealed record AgentHarnessIssue(AgentHarnessIssueKind Kind, string Subject = "")
{
    /// <summary>
    /// What is wrong, in a sentence for the log and for whoever wrote the team. Not translated.
    /// </summary>
    public string Description => this.Kind switch
    {
        AgentHarnessIssueKind.INVALID_HARNESS_ID => $"The ID '{this.Subject}' is not valid. {AgentHarnessIds.RULE}",
        AgentHarnessIssueKind.MISSING_NAME => "The team has no name or no description.",
        AgentHarnessIssueKind.NO_ROLE => "The team has no role.",
        AgentHarnessIssueKind.INVALID_ROLE_ID => $"The ID '{this.Subject}' of a role is not valid. {AgentHarnessIds.RULE}",
        AgentHarnessIssueKind.DUPLICATE_ROLE_ID => $"Several roles have the ID '{this.Subject}'.",
        AgentHarnessIssueKind.INCOMPLETE_ROLE => $"The role '{this.Subject}' has no name, no purpose, no description, or no system prompt.",
        AgentHarnessIssueKind.TOOL_NOT_FOR_AGENTS => $"No agent may have the tool '{this.Subject}'.",
        AgentHarnessIssueKind.REQUIRED_TOOL_MISSING => $"The role '{this.Subject}' requires a tool which is not among its tools.",
        AgentHarnessIssueKind.INVALID_LIMIT => $"The role '{this.Subject}' has a limit which is not above 0.",
        AgentHarnessIssueKind.UNKNOWN_CONTROL_TOOL => $"There is no control tool '{this.Subject}'.",
        AgentHarnessIssueKind.NO_ENDING_TOOL => $"The role '{this.Subject}' cannot end its work. It needs the control tool '{ToolSelectionRules.SUBMIT_REPORT_TOOL_ID}', or '{ToolSelectionRules.SUBMIT_PLAN_TOOL_ID}' when it decides nothing.",
        AgentHarnessIssueKind.DELEGATION_TOOL_MISSING => $"The role '{this.Subject}' hands out work in the flow, but lacks the control tool '{ToolSelectionRules.DELEGATE_TASKS_TOOL_ID}'.",
        AgentHarnessIssueKind.DELEGATION_TOOL_UNUSED => $"The role '{this.Subject}' has the control tool '{ToolSelectionRules.DELEGATE_TASKS_TOOL_ID}', but hands out no work in the flow.",

        AgentHarnessIssueKind.NOT_EXACTLY_ONE_TASK => "The flow needs exactly one station for the task.",
        AgentHarnessIssueKind.NO_RESULT => "The flow needs a station for the result.",
        AgentHarnessIssueKind.INVALID_STATION_ID => $"The ID '{this.Subject}' of a station is not valid. {AgentHarnessIds.RULE}",
        AgentHarnessIssueKind.DUPLICATE_STATION_ID => $"Several stations have the ID '{this.Subject}'.",
        AgentHarnessIssueKind.UNKNOWN_STATION_KIND => $"The station '{this.Subject}' has an unknown kind.",
        AgentHarnessIssueKind.STATION_WITHOUT_ROLE => $"No role works at the station '{this.Subject}'.",
        AgentHarnessIssueKind.ROLE_AT_WRONG_STATION => $"The station '{this.Subject}' has roles or is required, but it is no station for roles.",
        AgentHarnessIssueKind.UNKNOWN_ROLE => $"The flow names the role '{this.Subject}', which the team does not have.",
        AgentHarnessIssueKind.ROLE_WITHOUT_STATION => $"The role '{this.Subject}' has no station in the flow.",
        AgentHarnessIssueKind.ROLE_AT_SEVERAL_STATIONS => $"The flow names the role '{this.Subject}' more than once.",
        AgentHarnessIssueKind.UNKNOWN_HANDOVER_KIND => $"The handover {this.Subject} has an unknown kind.",
        AgentHarnessIssueKind.UNKNOWN_HANDOVER_STATION => $"The handover {this.Subject} names a station which does not exist.",
        AgentHarnessIssueKind.DUPLICATE_HANDOVER => $"The handover {this.Subject} exists more than once.",
        AgentHarnessIssueKind.HANDOVER_TO_TASK => $"The handover {this.Subject} leads back to the task.",
        AgentHarnessIssueKind.HANDOVER_FROM_RESULT => $"The handover {this.Subject} starts at the result, where the work ends.",
        AgentHarnessIssueKind.INVALID_DELEGATION => $"The delegation {this.Subject} has to lead from one station of a role to another, without an outcome and a maximum: the budget limits it.",
        AgentHarnessIssueKind.DELEGATED_STATION_HANDS_ON => $"The station '{this.Subject}' gets its work delegated, so it reports back and can hand nothing on.",
        AgentHarnessIssueKind.INVALID_MAXIMUM => $"The maximum of the handover {this.Subject} is not above 0.",
        AgentHarnessIssueKind.UNCLEAR_DECISION => $"The flow does not say clearly where the work goes from the station '{this.Subject}'. It needs a single way without an outcome, or one for APPROVED and one for NEEDS_CHANGES; a decision of the user always needs both, and several roles side by side can decide nothing.",
        AgentHarnessIssueKind.UNREACHABLE_STATION => $"The work never gets to the station '{this.Subject}'.",
        AgentHarnessIssueKind.DEAD_END => $"The work never gets from the station '{this.Subject}' to a result.",
        AgentHarnessIssueKind.ENDLESS_CIRCLE => $"The work can run in circles at the station '{this.Subject}' without an end. One of the handovers needs a maximum, or the user has to decide on the way.",
        AgentHarnessIssueKind.REQUIRED_STATION_AVOIDABLE => $"The work can get to a result without the required station '{this.Subject}'.",

        _ => this.Kind.ToString(),
    };
}