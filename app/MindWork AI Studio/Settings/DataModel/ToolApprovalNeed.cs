namespace AIStudio.Settings.DataModel;

/// <summary>
/// Whether the calls of a tool collection require the confirmation of the user, see DataTools.ToolApprovalByToolId.
/// </summary>
/// <remarks>
/// Which tools need a confirmation depends on where an organization stands: a web search is a matter of course for
/// many, while a search of the mailboxes sends queries to a provider in the cloud for some and stays on servers of
/// their own for others. So the user and the organization decide this per collection, and the kind of outbound data
/// of the tools only sets the default, see ToolApprovalRules.RequiresApprovalByDefault. It counts while
/// DataTools.ToolApprovalMode asks for the tools which require confirmation, the default mode.<br/><br/>
/// Stored by its name, as the configuration plugins write it. REQUIRED comes first, so that a name nobody knows reads
/// as the safe one.
/// </remarks>
public enum ToolApprovalNeed
{
    /// <summary>
    /// Every call of the collection asks first, unless its tool exempts a single call, see IToolImplementation.IsCallExemptFromApproval.
    /// </summary>
    REQUIRED,

    /// <summary>
    /// The calls of the collection run without asking.
    /// </summary>
    NOT_REQUIRED,
}