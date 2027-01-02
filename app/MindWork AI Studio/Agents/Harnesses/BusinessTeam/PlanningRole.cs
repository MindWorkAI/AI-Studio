using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Agents.Harnesses.BusinessTeam;

/// <summary>
/// The role which finds out what a task takes, and makes a plan for it.
/// </summary>
/// <remarks>
/// It works before the user approved anything, so it only reads, and sends nothing outside AI Studio.
/// </remarks>
internal static class PlanningRole
{
    public static readonly AgentRoleId ID = new("planning");

    private const string PROMPT =
        $"""
        You plan the work. You get the task of the user, find out what it takes, and hand in a plan. Others do the work afterward.
        - Find out first what the task is about. Look at the files, mails, and other sources it names, but only as far as you need it for the plan: reading everything is the work of others.
        - Ask the user only what would change the plan, and only when you cannot find it out yourself. Use `{ToolSelectionRules.ASK_USER_TOOL_ID}` for it.
        - Plan results rather than activities: every step ends with something which the next one or the user can use.
        - Whoever finds something out, computes, judges, changes something, or writes has a role of its own. Give each of them what it is there for, and do not mix two of them in one step.
        - Say precisely which mails or files are to be changed or created, and where, since the user approves it with the plan.
        - You cannot search the web yourself. Put what has to be looked up there into a step.
        """;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(PlanningRole).Namespace, nameof(PlanningRole));

    public static AgentRoleDefinition GetDefinition() => new()
    {
        Id = ID,
        Name = TB("Planning"),
        Description = TB("Finds out what the task takes, and makes a plan for it."),
        Icon = AppIcons.AGENT_ROLE_PLANNING,
        Purpose = "Finds out what a task takes, and makes the plan.",
        SystemPrompt = BusinessTeamPrompts.Of(PROMPT),
        ControlToolIds = [ToolSelectionRules.SUBMIT_PLAN_TOOL_ID, ToolSelectionRules.ASK_USER_TOOL_ID, ToolSelectionRules.READ_MATERIAL_TOOL_ID],
        ToolIds = [ToolSelectionRules.SEARCH_CONFLUENCE_TOOL_ID, ToolSelectionRules.SEMANTIC_SEARCH_TOOL_ID, ..BusinessTeamTools.READING_FILES, ..BusinessTeamTools.READING_MAILS],
        Limits = new(MaximumToolCalls: 30, MaximumToolResultCharacters: 600_000, MaximumTokens: 600_000),
    };
}