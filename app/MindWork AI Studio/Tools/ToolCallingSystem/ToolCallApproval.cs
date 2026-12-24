namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What became of a tool call which may need the confirmation of the user, see ToolApprovalRules.
/// </summary>
/// <param name="Decision">How the user allowed the call; NONE when it needed no confirmation, or when it may not run.</param>
/// <param name="DeclinedMessage">What the model reads instead of a result when the call may not run, otherwise null.</param>
/// <param name="ConfirmedRequirement">The requirement of the call the user allowed, see ToolExecutionContext.ConfirmedRequirement; BY_MODE when nobody was asked.</param>
/// <param name="ChangedArgumentsJson">The arguments the call runs with when the user changed them before allowing it, otherwise null, see ToolApprovalRequest.AdjustAsync.</param>
public readonly record struct ToolCallApproval(ToolApprovalDecision Decision, string? DeclinedMessage, ToolApprovalRequirement ConfirmedRequirement = ToolApprovalRequirement.BY_MODE, string? ChangedArgumentsJson = null)
{
    /// <summary>
    /// A call which needs no confirmation.
    /// </summary>
    public static readonly ToolCallApproval NOT_NEEDED = new(ToolApprovalDecision.NONE, null);

    /// <summary>
    /// A call the user declined.
    /// </summary>
    public static readonly ToolCallApproval DECLINED_BY_USER = new(ToolApprovalDecision.DECLINE, ToolApprovalRules.DECLINED_BY_USER);

    /// <summary>
    /// A call which needs confirmation where nobody can give it. Nobody decided, hence NONE.
    /// </summary>
    public static readonly ToolCallApproval NOBODY_TO_CONFIRM = new(ToolApprovalDecision.NONE, ToolApprovalRules.NOBODY_TO_CONFIRM);

    /// <summary>
    /// A call of an allowed tool which needs a confirmation of its own where nobody can give it, see IToolImplementation.GetCallApprovalRequirementAsync.
    /// </summary>
    public static readonly ToolCallApproval NOBODY_TO_CONFIRM_THIS_CALL = new(ToolApprovalDecision.NONE, ToolApprovalRules.NOBODY_TO_CONFIRM_THIS_CALL);

    /// <summary>
    /// A call the user allowed.
    /// </summary>
    /// <param name="decision">How the user allowed it.</param>
    /// <param name="requirement">The requirement of the call as the user allowed it.</param>
    /// <param name="changedArgumentsJson">The arguments the user changed the call to before allowing it, or null when the call runs as the model sent it.</param>
    public static ToolCallApproval Allowed(ToolApprovalDecision decision, ToolApprovalRequirement requirement, string? changedArgumentsJson = null) => new(decision, null, requirement, changedArgumentsJson);
}