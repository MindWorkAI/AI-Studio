namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What became of a change the user chose for a tool call, see ToolCallAdjustment.
/// </summary>
/// <param name="ArgumentsJson">The arguments of the changed call, or null when the change was refused.</param>
/// <param name="RefusalMessage">Why the change could not be made, for the user, or null when it was made.</param>
public sealed record ToolCallAdjustmentResult(string? ArgumentsJson, string? RefusalMessage)
{
    /// <summary>
    /// A change which was made.
    /// </summary>
    /// <param name="argumentsJson">The arguments of the changed call.</param>
    public static ToolCallAdjustmentResult Adjusted(string argumentsJson) => new(argumentsJson, null);

    /// <summary>
    /// A change which could not be made. The call stays as it was.
    /// </summary>
    /// <param name="message">Why, for the user: a statement in a whole sentence, such as that the folder is excluded.</param>
    public static ToolCallAdjustmentResult Refused(string message) => new(null, message);
}