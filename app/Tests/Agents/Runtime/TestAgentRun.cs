using AIStudio.Agents.Harnesses;
using AIStudio.Agents.Runtime;
using AIStudio.Agents.Sessions;
using AIStudio.Tests.Agents.Harnesses;

namespace AIStudio.Tests.Agents.Runtime;

/// <summary>
/// A run of an agent team for tests, which only notes what its control tools ask for.
/// </summary>
internal sealed class TestAgentRun(params string[] controlToolIds) : IAgentRun
{
    /// <summary>
    /// The ID of the role which works in the run.
    /// </summary>
    public string RoleId { get; init; } = "lead";

    /// <summary>
    /// The team, with every tool it wants.
    /// </summary>
    public AgentTeamReadiness Team { get; init; } = TeamWithout();

    /// <summary>
    /// The answer of the user to any question.
    /// </summary>
    public string? Answer { get; init; }

    /// <summary>
    /// What becomes of a task. Without it, every task fails without a report.
    /// </summary>
    public Func<AgentDelegation, Task<AgentDelegationResult>> Work { get; init; } = delegation => Task.FromResult(new AgentDelegationResult(delegation, AgentReportOutcome.FAILED) { Reason = "Nobody was there." });

    public List<AgentPlan> SubmittedPlans { get; } = [];

    public List<AgentReport> SubmittedReports { get; } = [];

    public List<AgentDelegation> Delegations { get; } = [];

    public List<AgentQuestion> Questions { get; } = [];

    /// <inheritdoc />
    public IReadOnlyList<string> ControlToolIds => controlToolIds;

    /// <inheritdoc />
    public IReadOnlySet<string> AllowedToolIds => new HashSet<string>(StringComparer.Ordinal);

    /// <inheritdoc />
    public AgentSessionKey SessionKey { get; init; }

    /// <inheritdoc />
    public AgentRoleDefinition Role => this.Team.Definition.Roles.Single(role => role.Id.Value == this.RoleId);

    /// <inheritdoc />
    public IReadOnlyList<AgentRoleReadiness> TeamRoles => [..this.Team.Roles.Where(role => role.CanWork)];

    /// <inheritdoc />
    public AgentFlow Flow => this.Team.Flow;

    /// <inheritdoc />
    public AgentPlan? Plan { get; init; }

    /// <inheritdoc />
    public Task SubmitPlanAsync(AgentPlan plan, CancellationToken token)
    {
        this.SubmittedPlans.Add(plan);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task SubmitReportAsync(AgentReport report, CancellationToken token)
    {
        this.SubmittedReports.Add(report);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AgentDelegationResult>> DelegateAsync(IReadOnlyList<AgentDelegation> delegations, CancellationToken token)
    {
        this.Delegations.AddRange(delegations);
        return await Task.WhenAll(delegations.Select(this.Work));
    }

    /// <inheritdoc />
    public Task UpdatePlanStepAsync(int stepId, AgentPlanStepStatus status, string reason, CancellationToken token)
    {
        var step = this.Plan!.Steps.Single(step => step.Id == stepId);
        step.Status = status;
        step.StatusReason = reason;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<string?> AskUserAsync(AgentQuestion question, CancellationToken token)
    {
        this.Questions.Add(question);
        return Task.FromResult(this.Answer);
    }

    /// <summary>
    /// The full team for tests, without some of its tools.
    /// </summary>
    internal static AgentTeamReadiness TeamWithout(params string[] missingToolIds)
    {
        var team = TestTeams.FullTeam();
        return AgentTeamReadiness.Of(team, areToolsEnabled: true, team.Roles.SelectMany(role => role.ToolIds).Except(missingToolIds).ToHashSet(StringComparer.Ordinal));
    }
}