namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// A tool call as the confirmation shows it: its arguments, what it is about to do, and what the user may change about it.
/// </summary>
/// <param name="ArgumentsJson">The arguments the call runs with once the user confirms it.</param>
/// <param name="Description">What the call is about to do, see ToolExecutor.DescribeCallAsync.</param>
/// <param name="Adjustment">What the user may change about the call, or null when nothing, see ToolExecutor.GetCallAdjustmentAsync.</param>
public sealed record ProposedToolCall(string ArgumentsJson, ToolCallDescription Description, ToolCallAdjustment? Adjustment);