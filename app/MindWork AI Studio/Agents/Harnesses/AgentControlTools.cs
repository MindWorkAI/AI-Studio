using System.Collections.Frozen;

using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Agents.Harnesses;

/// <summary>
/// The tools with which the roles of an agent team steer the work itself, see AgentRoleDefinition.ControlToolIds.
/// </summary>
public static class AgentControlTools
{
    /// <summary>
    /// The IDs of all of them.
    /// </summary>
    public static readonly FrozenSet<string> TOOL_IDS = new[]
    {
        ToolSelectionRules.SUBMIT_PLAN_TOOL_ID,
        ToolSelectionRules.SUBMIT_REPORT_TOOL_ID,
        ToolSelectionRules.DELEGATE_TASKS_TOOL_ID,
        ToolSelectionRules.UPDATE_PLAN_STEP_TOOL_ID,
        ToolSelectionRules.ASK_USER_TOOL_ID,
        ToolSelectionRules.READ_MATERIAL_TOOL_ID,
        ToolSelectionRules.LIST_MATERIALS_TOOL_ID,
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// The IDs of those which end a run, for ToolCallingPolicy.EndingToolIds. Every role needs one of them.
    /// </summary>
    public static readonly FrozenSet<string> ENDING_TOOL_IDS = new[]
    {
        ToolSelectionRules.SUBMIT_PLAN_TOOL_ID,
        ToolSelectionRules.SUBMIT_REPORT_TOOL_ID,
    }.ToFrozenSet(StringComparer.Ordinal);
}