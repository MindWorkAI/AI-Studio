using System.Collections.Frozen;

using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Agents.Harnesses;

/// <summary>
/// The tools a role of an agent team may have, with what each of them lets the role do.
/// </summary>
/// <remarks>
/// A role names single tools out of this list, never a whole collection. So a new tool of the app reaches no role by
/// itself: whoever adds one decides here whether agents may have it at all, and in the roles who gets it.
/// AgentToolCatalogTests fails until that decision is made.<br/><br/>
/// The control tools, such as the one which hands in a report, are no part of it: they serve the work itself and let no
/// role do anything the user has to know about.
/// </remarks>
public static class AgentToolCatalog
{
    private const AgentToolRights READS = AgentToolRights.READS_PRIVATE_CONTENT;

    /// <summary>
    /// What each tool lets a role do, by the ID of the tool.
    /// </summary>
    public static readonly FrozenDictionary<string, AgentToolRights> RIGHTS_BY_TOOL_ID = new Dictionary<string, AgentToolRights>(StringComparer.Ordinal)
    {
        [ToolSelectionRules.WEB_SEARCH_TOOL_ID] = AgentToolRights.SEARCHES_THE_WEB,
        [ToolSelectionRules.READ_WEB_PAGE_TOOL_ID] = AgentToolRights.SEARCHES_THE_WEB,
        [ToolSelectionRules.SEARCH_LITERATURE_TOOL_ID] = AgentToolRights.SEARCHES_THE_WEB,
        [ToolSelectionRules.READ_PAPER_TOOL_ID] = AgentToolRights.SEARCHES_THE_WEB,

        [ToolSelectionRules.SEARCH_CONFLUENCE_TOOL_ID] = READS,
        [ToolSelectionRules.SEMANTIC_SEARCH_TOOL_ID] = READS,

        [ToolSelectionRules.FIND_FILES_TOOL_ID] = READS,
        [ToolSelectionRules.GET_FILE_OUTLINE_TOOL_ID] = READS,
        [ToolSelectionRules.READ_FILE_TOOL_ID] = READS,
        [ToolSelectionRules.SEARCH_IN_FILE_TOOL_ID] = READS,
        [ToolSelectionRules.READ_IMAGE_TOOL_ID] = READS,
        [ToolSelectionRules.TRANSCRIBE_MEDIA_TOOL_ID] = READS,

        [ToolSelectionRules.SEARCH_MAILS_TOOL_ID] = READS,
        [ToolSelectionRules.READ_MAIL_TOOL_ID] = READS,
        [ToolSelectionRules.CHECK_MAIL_TRUST_TOOL_ID] = READS,
        [ToolSelectionRules.COUNT_MAILS_TOOL_ID] = READS,
        [ToolSelectionRules.LIST_MAIL_FOLDERS_TOOL_ID] = READS,
        [ToolSelectionRules.MARK_MAILS_TOOL_ID] = READS | AgentToolRights.CHANGES_CONTENT,
        [ToolSelectionRules.MOVE_MAILS_TOOL_ID] = READS | AgentToolRights.CHANGES_CONTENT,
        [ToolSelectionRules.CREATE_MAIL_FOLDER_TOOL_ID] = READS | AgentToolRights.CHANGES_CONTENT,

        [ToolSelectionRules.CALCULATE_TOOL_ID] = AgentToolRights.NONE,
        [ToolSelectionRules.COMPUTE_SYMBOLICALLY_TOOL_ID] = AgentToolRights.NONE,
        [ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID] = AgentToolRights.NONE,
        [ToolSelectionRules.LOOK_UP_FORMULA_TOOL_ID] = AgentToolRights.NONE,
        [ToolSelectionRules.FINANCIAL_MATHEMATICS_TOOL_ID] = AgentToolRights.NONE,
        [ToolSelectionRules.AMORTIZATION_SCHEDULE_TOOL_ID] = AgentToolRights.NONE,
        [ToolSelectionRules.DEPRECIATION_SCHEDULE_TOOL_ID] = AgentToolRights.NONE,
        [ToolSelectionRules.READ_RESULT_TOOL_ID] = AgentToolRights.NONE,

        [ToolSelectionRules.WRITE_FILE_TOOL_ID] = AgentToolRights.CREATES_FILES,
        [ToolSelectionRules.CREATE_DOCUMENT_TOOL_ID] = AgentToolRights.CREATES_FILES,
        [ToolSelectionRules.CREATE_TABLE_TOOL_ID] = AgentToolRights.CREATES_FILES,
        [ToolSelectionRules.DESCRIBE_DOCUMENT_TEMPLATE_TOOL_ID] = AgentToolRights.NONE,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// What several tools together let a role do.
    /// </summary>
    /// <param name="toolIds">The IDs of the tools. One which no role may have adds nothing.</param>
    public static AgentToolRights RightsOf(IEnumerable<string> toolIds) => toolIds.Aggregate(AgentToolRights.NONE, (rights, toolId) => rights | RIGHTS_BY_TOOL_ID.GetValueOrDefault(toolId));
}