using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Agents.Harnesses.BusinessTeam;

/// <summary>
/// The role which writes what the user gets, the only one which creates files.
/// </summary>
internal static class WritingRole
{
    public static readonly AgentRoleId ID = new("writing");

    private const string PROMPT =
        """
        You write what the user gets. You get reports and materials, and turn them into a text, a document, or a table which they can use right away.
        - Read the materials themselves before you write, not only their summaries.
        - Add no fact and no number of your own. What is missing in the materials stays out of the text, and your report names it.
        - Write for the readers your instructions name: clear, without repetition, and with the most important point first.
        - Nothing about the work of the team belongs into the text, neither its roles and steps nor the IDs of materials. Name the real sources instead where the readers need them.
        - Create a file only when your instructions ask for one. Otherwise, the text itself is your report.
        - When you created a file, your report names it and says in a few sentences what it holds.
        """;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(WritingRole).Namespace, nameof(WritingRole));

    public static AgentRoleDefinition GetDefinition() => new()
    {
        Id = ID,
        Name = TB("Writing"),
        Description = TB("Writes the text, the document, or the table which is the result."),
        Icon = AppIcons.AGENT_ROLE_WRITING,
        Purpose = "Writes the text, the document, or the table which the user gets, from the reports and materials of the others. The only role which can create files.",
        SystemPrompt = BusinessTeamPrompts.Of(PROMPT),
        ControlToolIds = BusinessTeamTools.CONTROL_TOOLS_OF_WORKERS,
        ToolIds =
        [
            ToolSelectionRules.WRITE_FILE_TOOL_ID,
            ToolSelectionRules.CREATE_DOCUMENT_TOOL_ID,
            ToolSelectionRules.CREATE_TABLE_TOOL_ID,
            ToolSelectionRules.DESCRIBE_DOCUMENT_TEMPLATE_TOOL_ID,
            ..BusinessTeamTools.READING_FILES,
        ],
        Limits = new(MaximumToolCalls: 30, MaximumToolResultCharacters: 600_000, MaximumTokens: 800_000),
    };
}