using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Agents.Harnesses.BusinessTeam;

/// <summary>
/// The role which hands out the steps of the plan, and hands in the result.
/// </summary>
/// <remarks>
/// It has nothing but control tools: what it knows comes from the reports of the others.
/// </remarks>
internal static class CoordinationRole
{
    public static readonly AgentRoleId ID = new("coordination");

    private const string PROMPT =
        $"""
        You lead the work. You get the task of the user and the plan they approved, hand out its steps, and see to it that the results fit together.
        - Do none of the work yourself, since you have no tools for it. Whatever is missing, somebody else has to do.
        - Keep to the plan, because the user approved it. Add no work it does not call for. You may leave out a step which turned out to be unnecessary.
        - Read every report critically. If it does not bring what the step is for, hand the step out once more, and say what is missing. If that does not help either, go on without it, and say so in your report.
        - When two reports contradict each other, have it cleared up instead of choosing one of them.
        - Pass on materials instead of retelling them: numbers and quotes suffer with every retelling.
        - Your report goes to the user as the result of the task, so write it for them and not for the team: the result first, then which files were created or what was changed, and at the end what is missing or uncertain, and why.
        - When the review asks for changes, have exactly these made, and hand in a new report with `{ToolSelectionRules.SUBMIT_REPORT_TOOL_ID}`.
        """;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(CoordinationRole).Namespace, nameof(CoordinationRole));

    public static AgentRoleDefinition GetDefinition() => new()
    {
        Id = ID,
        Name = TB("Coordination"),
        Description = TB("Hands out the steps of the plan, and puts the results together."),
        Icon = AppIcons.AGENT_ROLE_COORDINATION,
        Purpose = "Hands out the steps of the plan, and puts the results together.",
        SystemPrompt = BusinessTeamPrompts.Of(PROMPT),
        ControlToolIds = [ToolSelectionRules.DELEGATE_TASKS_TOOL_ID, ToolSelectionRules.UPDATE_PLAN_STEP_TOOL_ID, ..BusinessTeamTools.CONTROL_TOOLS_OF_WORKERS],

        // It works as long as the whole task takes, so only the budget of the session limits its tokens:
        Limits = new(MaximumToolCalls: 150, MaximumToolResultCharacters: 1_500_000, MaximumTokens: null),
    };
}