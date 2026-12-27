namespace AIStudio.Settings.DataModel;

/// <summary>
/// Which tool calls the user confirms before they run, see ToolApprovalRules.
/// </summary>
/// <remarks>
/// The outbound data restriction of a chat applies in every mode: a tool which may not run in a
/// chat holding internal content does not run, whatever the user would confirm.<br/><br/>
/// The first member is the default, and it stays first: a stored name nobody knows, such as one of an
/// earlier version, reads as the first member.
/// </remarks>
public enum ToolApprovalMode
{
    /// <summary>
    /// Only calls of the tools which require confirmation, see DataTools.ToolApprovalByToolId. By default, these
    /// are the tools whose arguments leave for third parties, such as a web search.
    /// </summary>
    ASK_FOR_TOOLS_REQUIRING_APPROVAL,

    /// <summary>
    /// Every call of every tool, also those which stay with AI Studio or the organization.
    /// </summary>
    ASK_FOR_EVERY_TOOL,

    /// <summary>
    /// No call at all.
    /// </summary>
    NEVER_ASK,
}