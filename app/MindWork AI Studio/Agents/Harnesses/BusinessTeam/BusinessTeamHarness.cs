using AIStudio.Tools.PluginSystem;

namespace AIStudio.Agents.Harnesses.BusinessTeam;

/// <summary>
/// The team for office work, which comes with the app and is the default.
/// </summary>
/// <remarks>
/// It works along a plan which the user approved. Every result passes a review before the user gets it, which may ask for
/// changes twice. What a role can do follows from its tools alone, see the single roles.
/// </remarks>
public sealed class BusinessTeamHarness : IAgentHarness
{
    private static readonly AgentStationId TASK = new("task");
    private static readonly AgentStationId PLANNING = new("planning");
    private static readonly AgentStationId PLAN_APPROVAL = new("plan_approval");
    private static readonly AgentStationId COORDINATION = new("coordination");
    private static readonly AgentStationId WORK = new("work");
    private static readonly AgentStationId WRITING = new("writing");
    private static readonly AgentStationId REVIEW = new("review");
    private static readonly AgentStationId RESULT = new("result");

    /// <summary>
    /// How often the review may ask for changes.
    /// </summary>
    private const int MAXIMUM_REWORK = 2;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(BusinessTeamHarness).Namespace, nameof(BusinessTeamHarness));

    /// <inheritdoc />
    public AgentHarnessDefinition GetDefinition()
    {
        var planning = PlanningRole.GetDefinition();
        var coordination = CoordinationRole.GetDefinition();
        var writing = WritingRole.GetDefinition();
        var review = ReviewRole.GetDefinition();

        return new()
        {
            Id = AgentHarnessId.BUSINESS_TEAM,
            Name = TB("Business Team"),
            Description = TB("Works on larger office tasks, from research and calculations to sorting mails and writing documents."),
            Icon = AppIcons.AGENT_BUSINESS_TEAM,
            Roles = [planning, coordination, ResearchRole.GetDefinition(), CalculationRole.GetDefinition(), AnalysisRole.GetDefinition(), ProcessingRole.GetDefinition(), writing, review],
            Flow = new()
            {
                Stations =
                [
                    new() { Id = TASK, Kind = AgentFlowStationKind.TASK, Name = TB("Task") },
                    StationOf(PLANNING, planning),
                    new() { Id = PLAN_APPROVAL, Kind = AgentFlowStationKind.USER_DECISION, Name = TB("Approval of the plan") },
                    StationOf(COORDINATION, coordination),
                    new() { Id = WORK, Kind = AgentFlowStationKind.ROLES, Name = TB("Work"), RoleIds = [ResearchRole.ID, CalculationRole.ID, AnalysisRole.ID, ProcessingRole.ID] },
                    StationOf(WRITING, writing),
                    StationOf(REVIEW, review, isRequired: true),
                    new() { Id = RESULT, Kind = AgentFlowStationKind.RESULT, Name = TB("Result") },
                ],
                Handovers =
                [
                    new() { From = TASK, To = PLANNING, Kind = AgentFlowHandoverKind.NEXT },
                    new() { From = PLANNING, To = PLAN_APPROVAL, Kind = AgentFlowHandoverKind.NEXT },
                    new() { From = PLAN_APPROVAL, To = PLANNING, Kind = AgentFlowHandoverKind.NEXT, Outcome = AgentFlowOutcome.NEEDS_CHANGES, Label = TB("Changes wanted") },
                    new() { From = PLAN_APPROVAL, To = COORDINATION, Kind = AgentFlowHandoverKind.NEXT, Outcome = AgentFlowOutcome.APPROVED, Label = TB("Approved") },
                    new() { From = COORDINATION, To = WORK, Kind = AgentFlowHandoverKind.DELEGATION },
                    new() { From = COORDINATION, To = WRITING, Kind = AgentFlowHandoverKind.DELEGATION },
                    new() { From = COORDINATION, To = REVIEW, Kind = AgentFlowHandoverKind.NEXT },
                    new() { From = REVIEW, To = COORDINATION, Kind = AgentFlowHandoverKind.NEXT, Outcome = AgentFlowOutcome.NEEDS_CHANGES, Label = TB("Needs rework"), MaximumTimes = MAXIMUM_REWORK },
                    new() { From = REVIEW, To = RESULT, Kind = AgentFlowHandoverKind.NEXT, Outcome = AgentFlowOutcome.APPROVED, Label = TB("All good") },
                ],
            },
        };
    }

    private static AgentFlowStation StationOf(AgentStationId id, AgentRoleDefinition role, bool isRequired = false) => new() { Id = id, Kind = AgentFlowStationKind.ROLES, Name = role.Name, RoleIds = [role.Id], IsRequired = isRequired };
}