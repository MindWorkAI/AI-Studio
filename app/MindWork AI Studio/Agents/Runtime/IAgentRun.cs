using AIStudio.Agents.Harnesses;
using AIStudio.Agents.Sessions;
using AIStudio.Tools.ToolCallingSystem.Harness;

namespace AIStudio.Agents.Runtime;

/// <summary>
/// One run of an agent team, as its control tools see it: whom they work for, and who does what the model asks for.
/// </summary>
/// <remarks>
/// A run sets itself as ChatThread.RuntimeToolHarness of its thread, where the control tools find it, see AgentControlTool.
/// They read and check what the model passes, and leave everything else to the run. Without a run, none of them is offered.
/// </remarks>
public interface IAgentRun : IToolHarness
{
    /// <summary>
    /// The session the run belongs to.
    /// </summary>
    public AgentSessionKey SessionKey { get; }

    /// <summary>
    /// The role whose model works in the run.
    /// </summary>
    public AgentRoleDefinition Role { get; }

    /// <summary>
    /// The roles of the team which can work, with the tools they have right now.
    /// </summary>
    public IReadOnlyList<AgentRoleReadiness> TeamRoles { get; }

    /// <summary>
    /// How the team works, without the roles which cannot work.
    /// </summary>
    public AgentFlow Flow { get; }

    /// <summary>
    /// The plan which the user approved, with the current status of its steps, or null when there is none yet.
    /// </summary>
    public AgentPlan? Plan { get; }

    /// <summary>
    /// Takes the plan with which the run ends.
    /// </summary>
    /// <param name="plan">The plan. Its steps have their numbers, its texts passed the prompt injection filter, and nobody approved it yet.</param>
    /// <param name="token">The cancellation token.</param>
    public Task SubmitPlanAsync(AgentPlan plan, CancellationToken token);

    /// <summary>
    /// Takes the report with which the run ends.
    /// </summary>
    /// <remarks>
    /// Where the flow leads on from the role by itself, e.g., from whoever hands out the work to the review, AI Studio
    /// starts the next station after this report. No tool does so, and the flow says how often it may happen.
    /// </remarks>
    /// <param name="report">The report.</param>
    /// <param name="token">The cancellation token.</param>
    public Task SubmitReportAsync(AgentReport report, CancellationToken token);

    /// <summary>
    /// Has other roles do some work, and waits until all of them are done.
    /// </summary>
    /// <remarks>
    /// The steps of the plan they work on are in progress from then on. The run itself takes over what the reports demand
    /// from the result of the tool.
    /// </remarks>
    /// <param name="delegations">The tasks, which may all be done side by side.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>One result for each task, in the same order.</returns>
    public Task<IReadOnlyList<AgentDelegationResult>> DelegateAsync(IReadOnlyList<AgentDelegation> delegations, CancellationToken token);

    /// <summary>
    /// Changes the status of a step of the plan.
    /// </summary>
    /// <param name="stepId">The number of the step, which the plan has.</param>
    /// <param name="status">The new status, which the step may have next, see AgentPlanStepStatusExtensions.</param>
    /// <param name="reason">Why, or empty when there is nothing to say. Never empty for a step which the team leaves out.</param>
    /// <param name="token">The cancellation token.</param>
    public Task UpdatePlanStepAsync(int stepId, AgentPlanStepStatus status, string reason, CancellationToken token);

    /// <summary>
    /// Asks the user, and waits for the answer.
    /// </summary>
    /// <param name="question">The question.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>What the user answered, or null when they leave the decision to the team.</returns>
    public Task<string?> AskUserAsync(AgentQuestion question, CancellationToken token);
}