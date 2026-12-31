namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// How firmly a tool insists that the user confirms its calls, see IToolImplementation.ApprovalRequirement.
/// </summary>
/// <remarks>
/// Most tools leave it to the user and to the organization how much they are asked, see DataTools.ToolApprovalMode.
/// Some tools act in a way nobody should allow by a setting alone, such as searching the computer of the user or
/// changing files: they ask whatever the mode says, and neither the user nor the organization can switch that
/// off. The tool decides this for itself, since only the tool knows what its calls do. It may raise a single call as
/// well, see IToolImplementation.GetCallApprovalRequirementAsync. The members go from the loosest to the strictest,
/// which ToolApprovalRules.StricterOf relies on. See "Confirming Tool Calls" in documentation/Tools.md.
/// </remarks>
public enum ToolApprovalRequirement
{
    /// <summary>
    /// The tool asks as ToolApprovalMode says, and as the user and the organization decided for its collection, see
    /// ToolRegistry.GetApprovalNeedResolution. The default.
    /// </summary>
    BY_MODE,

    /// <summary>
    /// The tool asks in every mode, also when the user chose never to be asked.
    /// </summary>
    /// <remarks>
    /// Where the organization permits it, the user may still allow the tool for the whole chat, or once before an
    /// assistant runs it out of sight. So a tool which changes something may only stay here when the user can undo
    /// each change in the app, see MailboxChangeService.
    /// </remarks>
    ALWAYS,

    /// <summary>
    /// The tool asks for every single call, in every mode.
    /// </summary>
    /// <remarks>
    /// No allowance counts, neither for the whole chat nor one given beforehand, so the tool never runs where
    /// nobody can confirm a call, such as in a request an assistant runs out of sight. The same holds for a single
    /// call which a tool raised to this requirement, while its other calls keep to the one of the tool.
    /// </remarks>
    EVERY_CALL,
}