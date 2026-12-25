namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// A tool call as the confirmation shows it: its arguments, what it is about to do, and what the user may change about it.
/// </summary>
/// <param name="ArgumentsJson">The arguments the call runs with once the user confirms it.</param>
/// <param name="Requirement">How firmly the call insists on being confirmed, see ToolExecutor.GetCallApprovalRequirementAsync. A changed call may need another one, e.g., when its file exists in the folder the user chose.</param>
/// <param name="Description">What the call is about to do, see IToolImplementation.DescribeCallAsync.</param>
/// <param name="Adjustment">What the user may change about the call, or null when nothing, see IToolImplementation.GetCallAdjustmentAsync.</param>
public sealed record ProposedToolCall(string ArgumentsJson, ToolApprovalRequirement Requirement, ToolCallDescription Description, ToolCallAdjustment? Adjustment);