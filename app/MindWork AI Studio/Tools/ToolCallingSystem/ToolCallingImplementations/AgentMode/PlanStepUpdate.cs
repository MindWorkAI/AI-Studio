using AIStudio.Agents.Sessions;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.AgentMode;

/// <summary>
/// What a call of update_plan_step asks for.
/// </summary>
/// <param name="Step">The step of the plan.</param>
/// <param name="Status">Its new status, which it may have next.</param>
/// <param name="Reason">Why, or empty.</param>
internal sealed record PlanStepUpdate(AgentPlanStep Step, AgentPlanStepStatus Status, string Reason);