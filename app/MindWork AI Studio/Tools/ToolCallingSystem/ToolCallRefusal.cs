namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Why a tool refuses a call before anybody is asked to confirm it, see ToolExecutor.ProposeCallAsync.
/// </summary>
/// <remarks>
/// The model reads it right away and may correct its call, since a question about a call which never runs would only cost
/// the user a click. Such a call never starts, not even to fail the same way: until then, the reason might be gone, and the
/// call would run without the confirmation it needs.
/// </remarks>
/// <param name="Status">ERROR when the tool cannot use the arguments, BLOCKED when the tool or AI Studio does not allow the call.</param>
/// <param name="Message">Why, as the exception of the tool says it.</param>
/// <param name="ErrorCode">The code for the reason, see ToolExecutionBlockedException.ErrorCode; empty when there is none.</param>
public sealed record ToolCallRefusal(ToolInvocationTraceStatus Status, string Message, string ErrorCode = "");