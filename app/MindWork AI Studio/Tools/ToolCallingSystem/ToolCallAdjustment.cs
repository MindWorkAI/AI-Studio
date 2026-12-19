namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What the user may change about a tool call while it waits for the confirmation, see IToolImplementation.GetCallAdjustmentAsync.
/// </summary>
/// <remarks>
/// Belongs to the call as it stands: once the user changed it, the loop asks the tool again for the changed call,
/// see ToolApprovalRequest.AdjustAsync. So a tool may capture the arguments in ApplyAsync, and the token of the
/// request as well, which ends the wait for the confirmation.
/// </remarks>
public sealed class ToolCallAdjustment
{
    /// <summary>
    /// What the user may change, which decides how the confirmation asks for it.
    /// </summary>
    public required ToolCallAdjustmentKind Kind { get; init; }

    /// <summary>
    /// For FOLDER, the folders the call works in as it stands, as full paths. The folder selection opens in the first one.
    /// </summary>
    public IReadOnlyList<string> Folders { get; init; } = [];

    /// <summary>
    /// Applies what the user chose, such as the full path of a folder, and returns the arguments of the changed call or why the choice cannot count.
    /// </summary>
    /// <remarks>
    /// Never throws for a choice it refuses: the user learns the reason from the result, and the call stays as it was.
    /// </remarks>
    public required Func<string, Task<ToolCallAdjustmentResult>> ApplyAsync { get; init; }
}