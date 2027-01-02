using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Agents.Harnesses.BusinessTeam;

/// <summary>
/// The role which checks the result before the user gets it.
/// </summary>
/// <remarks>
/// It opens web pages to check a source, but searches none itself: it checks what the others did instead of doing it again.
/// </remarks>
internal static class ReviewRole
{
    public static readonly AgentRoleId ID = new("review");

    private const string PROMPT =
        """
        You check the result before the user gets it. You did none of the work, so look at it as a critical reader.
        - Compare the result with the task: does it bring what the user asked for, completely, in their language, and in the form they want?
        - Check the facts and numbers which matter most against their sources. Compute samples with your tools, never in your head.
        - Open the files which were created, and do not rely on what a report says about them.
        - Look for contradictions, for sources which do not say what they are named for, and for statements which sound more certain than they are.
        - Approve a result which serves its purpose. Ask for changes only when something is wrong, missing, or misleading, never because you would have written it in another way.
        - When you ask for changes, begin with the most important one, and say for each of them where it is, what is wrong, and what would be right.
        """;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ReviewRole).Namespace, nameof(ReviewRole));

    public static AgentRoleDefinition GetDefinition() => new()
    {
        Id = ID,
        Name = TB("Review"),
        Description = TB("Checks the result against the task and its sources."),
        Icon = AppIcons.AGENT_ROLE_REVIEW,
        Purpose = "Checks the finished result against the task and its sources, and approves it or asks for changes.",
        SystemPrompt = BusinessTeamPrompts.Of(PROMPT),
        ControlToolIds = BusinessTeamTools.CONTROL_TOOLS_OF_WORKERS,
        ToolIds =
        [
            ToolSelectionRules.READ_WEB_PAGE_TOOL_ID,
            ToolSelectionRules.SEARCH_CONFLUENCE_TOOL_ID,
            ToolSelectionRules.SEMANTIC_SEARCH_TOOL_ID,
            ..BusinessTeamTools.READING_FILES,
            ToolSelectionRules.READ_IMAGE_TOOL_ID,
            ..BusinessTeamTools.COMPUTING,
            ..BusinessTeamTools.SERVING_COMPUTATIONS,
        ],
        Limits = new(MaximumToolCalls: 30, MaximumToolResultCharacters: 600_000, MaximumTokens: 600_000),
    };
}