namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// How much the tools may contribute to one answer, decided once per request.
/// </summary>
/// <remarks>
/// The limits travel with the request in ToolCallingLoopContext.Limits, so all of its rounds keep to the same
/// numbers, also when somebody changes the settings meanwhile. Whichever limit is reached first ends the tool
/// calls of the answer, see ToolSelectionRules.GetToolCallsUnavailableInstruction.
/// </remarks>
/// <param name="MaxToolCalls">How many tool calls the model may make. Declined and invalid calls count as well.</param>
/// <param name="MaxResultCharacters">How many characters the results of all calls may have together, see ToolCallOutcome.ResultBudgetCharacters.</param>
public sealed record ToolCallLimits(int MaxToolCalls, long MaxResultCharacters)
{
    /// <summary>
    /// The limits of a request which says nothing about its settings or its model.
    /// </summary>
    public static readonly ToolCallLimits DEFAULT = new(ToolSelectionRules.DEFAULT_MAX_TOOL_CALLS, ToolSelectionRules.DEFAULT_MAX_TOOL_RESULT_CHARACTERS);
}