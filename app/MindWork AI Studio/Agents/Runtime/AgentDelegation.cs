using AIStudio.Agents.Harnesses;

namespace AIStudio.Agents.Runtime;

/// <summary>
/// A task which one role of an agent team hands to another.
/// </summary>
/// <remarks>
/// The texts passed the prompt injection filter. They are everything the other role learns, besides the materials.
/// </remarks>
/// <param name="StepId">The number of the step of the plan which the task belongs to.</param>
/// <param name="RoleId">The ID of the role which does the task.</param>
/// <param name="Title">What the task is about, in a few words.</param>
/// <param name="Instructions">What the role has to do.</param>
/// <param name="MaterialIds">The IDs of the materials which the role is to read. All of them exist.</param>
public sealed record AgentDelegation(int StepId, AgentRoleId RoleId, string Title, string Instructions, IReadOnlyList<string> MaterialIds)
{
    /// <summary>
    /// Whether the role is to search outside AI Studio, knowing nothing but the instructions.
    /// </summary>
    /// <remarks>
    /// Its run does not take over what the run which hands out the task has read. So the user has to have approved the
    /// instructions as soon as that was something internal, see IsApprovedWithPlan.
    /// </remarks>
    public bool IsSearchRequest { get; init; }

    /// <summary>
    /// Whether the plan holds this search request word for word, for the same role, so that the user approved it with the plan.
    /// </summary>
    /// <remarks>
    /// Never true for the instructions of a step which the plan does not mark as a search request: these may name
    /// something confidential, and the user approved them as work within AI Studio.
    /// </remarks>
    public bool IsApprovedWithPlan { get; init; }
}