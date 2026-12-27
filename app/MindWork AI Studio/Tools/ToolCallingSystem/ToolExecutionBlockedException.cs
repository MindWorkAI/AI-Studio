namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// A call which AI Studio or the tool itself refuses on purpose, e.g., because a setting forbids it.
/// </summary>
/// <param name="message">Why the call was refused. The model reads it instead of a result, and the user sees it at the call.</param>
/// <param name="errorCode">A code for the reason, for a tool whose refusals call for different reactions of the model, e.g., EXISTS; empty when the message says it all.</param>
public sealed class ToolExecutionBlockedException(string message, string errorCode = "") : Exception(message)
{
    /// <summary>
    /// The code for the reason; empty when there is none. With a code, the model reads a JSON object which holds both.
    /// </summary>
    public string ErrorCode => errorCode;
}