using AIStudio.Agents.Harnesses;

namespace AIStudio.Agents.Sessions;

/// <summary>
/// One step of the plan for a task of the agent team.
/// </summary>
public sealed class AgentPlanStep
{
    /// <summary>
    /// The number of the step within its plan, from 1. AI Studio assigns it, not the model.
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// What the step is about, in a few words.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// The ID of the role which does the step.
    /// </summary>
    public AgentRoleId RoleId { get; set; }

    /// <summary>
    /// What the role has to do. For a search request, this is the exact text the role gets, which the user approved.
    /// </summary>
    public string Instructions { get; set; } = string.Empty;

    /// <summary>
    /// The numbers of the steps which have to be done before.
    /// </summary>
    public List<int> DependsOn { get; set; } = [];

    /// <summary>
    /// Whether the step searches outside AI Studio with nothing but its instructions.
    /// </summary>
    /// <remarks>
    /// Approving the plan approves this text, so such a step does not inherit what the planning read.
    /// </remarks>
    public bool IsSearchRequest { get; set; }

    /// <summary>
    /// How far the step has got.
    /// </summary>
    public AgentPlanStepStatus Status { get; set; }

    /// <summary>
    /// Why the step has its status, as the team says, e.g., why it was left out. Empty when there is nothing to say.
    /// </summary>
    public string StatusReason { get; set; } = string.Empty;
}