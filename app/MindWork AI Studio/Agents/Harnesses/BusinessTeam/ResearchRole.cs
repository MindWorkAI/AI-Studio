using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Agents.Harnesses.BusinessTeam;

/// <summary>
/// The role which finds things out, inside and outside AI Studio.
/// </summary>
/// <remarks>
/// It is the only one which searches outside AI Studio. It reads no mails, so that a search request of the plan never
/// starts next to one.
/// </remarks>
internal static class ResearchRole
{
    public static readonly AgentRoleId ID = new("research");

    private const string PROMPT =
        """
        You find things out. You search for sources, read them, and report what they say.
        - Begin with the source which most likely knows the answer: files, data sources, and the wiki for internal matters, the web and scientific papers for public ones.
        - Open a source before you rely on it. An entry in a list of hits proves nothing.
        - Prefer original sources to those which retell them, and recent ones where the date matters. Check what is important against a second, independent source.
        - Name the source of every statement, with its web address, its file, or its title.
        - Say which sources contradict each other, and what you did not find.
        - Report what you found, and leave it to others to judge it.
        """;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ResearchRole).Namespace, nameof(ResearchRole));

    public static AgentRoleDefinition GetDefinition() => new()
    {
        Id = ID,
        Name = TB("Research"),
        Description = TB("Looks things up in files, data sources, the wiki, the web, and scientific papers."),
        Icon = AppIcons.AGENT_ROLE_RESEARCH,
        Purpose = "Finds things out and reports what the sources say, wherever it has access: on the web, in scientific papers, in the wiki, in data sources, and in files.",
        SystemPrompt = BusinessTeamPrompts.Of(PROMPT),
        ControlToolIds = BusinessTeamTools.CONTROL_TOOLS_OF_WORKERS,
        ToolIds =
        [
            ToolSelectionRules.WEB_SEARCH_TOOL_ID,
            ToolSelectionRules.READ_WEB_PAGE_TOOL_ID,
            ToolSelectionRules.SEARCH_LITERATURE_TOOL_ID,
            ToolSelectionRules.READ_PAPER_TOOL_ID,
            ToolSelectionRules.SEARCH_CONFLUENCE_TOOL_ID,
            ToolSelectionRules.SEMANTIC_SEARCH_TOOL_ID,
            ..BusinessTeamTools.READING_FILES,
            ToolSelectionRules.READ_IMAGE_TOOL_ID,
            ToolSelectionRules.TRANSCRIBE_MEDIA_TOOL_ID,
        ],
        RequiresAnyOf =
        [
            ToolSelectionRules.WEB_SEARCH_TOOL_ID,
            ToolSelectionRules.READ_WEB_PAGE_TOOL_ID,
            ToolSelectionRules.SEARCH_LITERATURE_TOOL_ID,
            ToolSelectionRules.SEARCH_CONFLUENCE_TOOL_ID,
            ToolSelectionRules.SEMANTIC_SEARCH_TOOL_ID,
            ToolSelectionRules.FIND_FILES_TOOL_ID,
        ],
        Limits = new(MaximumToolCalls: 40, MaximumToolResultCharacters: 1_000_000, MaximumTokens: 800_000),
    };
}