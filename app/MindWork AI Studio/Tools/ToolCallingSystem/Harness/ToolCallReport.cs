namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// What happened to one tool call, see IToolCallingObserver.
/// </summary>
/// <param name="Round">The number of the round whose answer asked for the call, starting at 1.</param>
/// <param name="CallId">The ID of the call, as the model knows it.</param>
/// <param name="ToolId">
/// The ID of the tool. For a tool nobody offered, the name the model made up, and empty for a call whose arguments
/// nobody could read.
/// </param>
/// <param name="Status">What became of the call.</param>
/// <param name="Duration">
/// How long it took until the tool was done, without the time the user took to confirm the call, or null when nobody asked
/// the tool, such as after the user declined.
/// </param>
/// <param name="ResultCharacters">How many characters the model got to read.</param>
/// <param name="OffloadId">The ID under which the whole result is stored, or null when the model got all of it, see IToolResultOffloader.</param>
public sealed record ToolCallReport(int Round, string CallId, string ToolId, ToolInvocationTraceStatus Status, TimeSpan? Duration, int ResultCharacters, string? OffloadId);