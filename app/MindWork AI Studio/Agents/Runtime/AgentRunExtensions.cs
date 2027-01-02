using AIStudio.Agents.Harnesses;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Agents.Runtime;

/// <summary>
/// What the flow of a team says about who may do what in its plan.
/// </summary>
public static class AgentRunExtensions
{
    /// <param name="run">The run.</param>
    extension(IAgentRun run)
    {
        /// <summary>
        /// The roles which do the steps of a plan: all but those which plan and hand out the work.
        /// </summary>
        public IReadOnlyList<AgentRoleReadiness> GetRolesOfSteps() => [..run.TeamRoles.Where(role => !role.Role.ControlToolIds.Any(toolId => toolId is ToolSelectionRules.SUBMIT_PLAN_TOOL_ID or ToolSelectionRules.DELEGATE_TASKS_TOOL_ID))];

        /// <summary>
        /// The roles which decide whether the work is good. Their steps come last, and AI Studio sees to it that they happen.
        /// </summary>
        public IReadOnlyList<AgentRoleReadiness> GetReviewers() => [..run.GetRolesOfSteps().Where(role => run.IsReviewer(role.Role.Id))];

        /// <summary>
        /// The roles to which this run may hand out work.
        /// </summary>
        public IReadOnlyList<AgentRoleReadiness> GetRolesToDelegateTo()
        {
            var roleIds = run.Flow.GetRolesToDelegateTo(run.Role.Id);
            return [..run.TeamRoles.Where(role => roleIds.Contains(role.Role.Id, StringComparer.Ordinal))];
        }

        /// <summary>
        /// The roles which can search outside AI Studio for others, and can therefore take a search request.
        /// </summary>
        public IReadOnlyList<AgentRoleReadiness> GetSearchers() => [..run.GetRolesOfSteps().Where(role => role.Rights.HasFlag(AgentToolRights.SEARCHES_THE_WEB) && !run.IsReviewer(role.Role.Id))];

        /// <summary>
        /// Whether a role decides whether the work is good.
        /// </summary>
        /// <param name="roleId">The ID of the role.</param>
        public bool IsReviewer(string roleId) => run.Flow.IsDecidedBy(roleId);
    }
}