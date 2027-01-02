using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Agents.Harnesses.BusinessTeam;

/// <summary>
/// Tools which several roles of the business team have alike.
/// </summary>
/// <remarks>
/// They are lists of single tools on purpose, see AgentToolCatalog: a new tool of a collection does not get here by itself.
/// </remarks>
internal static class BusinessTeamTools
{
    /// <summary>
    /// Finds and reads the files which the task may read.
    /// </summary>
    public static readonly IReadOnlyList<string> READING_FILES =
    [
        ToolSelectionRules.FIND_FILES_TOOL_ID,
        ToolSelectionRules.GET_FILE_OUTLINE_TOOL_ID,
        ToolSelectionRules.READ_FILE_TOOL_ID,
        ToolSelectionRules.SEARCH_IN_FILE_TOOL_ID,
    ];

    /// <summary>
    /// Finds, reads, and checks mails, and changes nothing.
    /// </summary>
    public static readonly IReadOnlyList<string> READING_MAILS =
    [
        ToolSelectionRules.SEARCH_MAILS_TOOL_ID,
        ToolSelectionRules.READ_MAIL_TOOL_ID,
        ToolSelectionRules.CHECK_MAIL_TRUST_TOOL_ID,
        ToolSelectionRules.COUNT_MAILS_TOOL_ID,
        ToolSelectionRules.LIST_MAIL_FOLDERS_TOOL_ID,
    ];

    /// <summary>
    /// Computes something.
    /// </summary>
    public static readonly IReadOnlyList<string> COMPUTING =
    [
        ToolSelectionRules.CALCULATE_TOOL_ID,
        ToolSelectionRules.COMPUTE_SYMBOLICALLY_TOOL_ID,
        ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID,
        ToolSelectionRules.FINANCIAL_MATHEMATICS_TOOL_ID,
        ToolSelectionRules.AMORTIZATION_SCHEDULE_TOOL_ID,
        ToolSelectionRules.DEPRECIATION_SCHEDULE_TOOL_ID,
    ];

    /// <summary>
    /// Helps with computing, but computes nothing.
    /// </summary>
    public static readonly IReadOnlyList<string> SERVING_COMPUTATIONS =
    [
        ToolSelectionRules.LOOK_UP_FORMULA_TOOL_ID,
        ToolSelectionRules.READ_RESULT_TOOL_ID,
    ];

    /// <summary>
    /// What everybody needs who works on a task and reports about it.
    /// </summary>
    public static readonly IReadOnlyList<string> CONTROL_TOOLS_OF_WORKERS =
    [
        ToolSelectionRules.SUBMIT_REPORT_TOOL_ID,
        ToolSelectionRules.READ_MATERIAL_TOOL_ID,
        ToolSelectionRules.LIST_MATERIALS_TOOL_ID,
    ];
}