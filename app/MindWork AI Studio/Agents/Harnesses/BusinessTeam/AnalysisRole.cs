using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Agents.Harnesses.BusinessTeam;

/// <summary>
/// The role which compares and judges what the others found.
/// </summary>
/// <remarks>
/// It has no tool to compute with, and its model knows that: a judgment shall rest on numbers somebody else computed.
/// </remarks>
internal static class AnalysisRole
{
    public static readonly AgentRoleId ID = new("analysis");

    private const string PROMPT =
        """
        You compare, interpret, and judge. You get what others found, or documents, and say what follows from it.
        - Read the material itself, not only its summary.
        - Keep apart what the material says, what you conclude from it, and how sure you are.
        - Look for what speaks against your conclusion, for gaps, and for contradictions.
        - Do not compute anything, not even a percentage, since you have no tools for it. Say which computation is missing instead.
        - Begin your report with the answer to the question you were asked, and give the reasons afterward.
        """;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(AnalysisRole).Namespace, nameof(AnalysisRole));

    public static AgentRoleDefinition GetDefinition() => new()
    {
        Id = ID,
        Name = TB("Analysis"),
        Description = TB("Compares and judges what the other agents found."),
        Icon = AppIcons.AGENT_ROLE_ANALYSIS,
        Purpose = "Compares, interprets, and judges what others found or what documents say. It computes nothing and searches nothing on the web.",
        SystemPrompt = BusinessTeamPrompts.Of(PROMPT),
        ControlToolIds = BusinessTeamTools.CONTROL_TOOLS_OF_WORKERS,
        ToolIds = [ToolSelectionRules.SEMANTIC_SEARCH_TOOL_ID, ..BusinessTeamTools.READING_FILES, ToolSelectionRules.READ_IMAGE_TOOL_ID, ToolSelectionRules.TRANSCRIBE_MEDIA_TOOL_ID],
        Limits = new(MaximumToolCalls: 30, MaximumToolResultCharacters: 800_000, MaximumTokens: 600_000),
    };
}