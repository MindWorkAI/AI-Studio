namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What became of a tool call which may need the confirmation of the user, see ToolApprovalRules.
/// </summary>
/// <param name="Decision">How the user allowed the call; NONE when it needed no confirmation, or when it may not run.</param>
/// <param name="DeclinedMessage">What the model reads instead of a result when the call may not run because of a missing confirmation, otherwise null.</param>
/// <param name="ConfirmedRequirement">The requirement of the call the user allowed, see ToolExecutionContext.ConfirmedRequirement; BY_MODE when nobody was asked.</param>
/// <param name="ChangedArgumentsJson">The arguments the call runs with when the user changed them before allowing it, otherwise null, see ToolApprovalRequest.AdjustAsync.</param>
/// <param name="Refusal">Why the tool refuses the call, which the user was therefore not asked about, otherwise null. Such a call may not run.</param>
/// <param name="ConfirmedCall">The call as the user saw it when allowing it, see ToolExecutionContext.ConfirmedCall; null when nobody was asked about this call.</param>
public readonly record struct ToolCallApproval(ToolApprovalDecision Decision, string? DeclinedMessage, ToolApprovalRequirement ConfirmedRequirement = ToolApprovalRequirement.BY_MODE, string? ChangedArgumentsJson = null, ToolCallRefusal? Refusal = null, ProposedToolCall? ConfirmedCall = null)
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
    /// A call which runs without a question, since the user allowed its tool for the rest of the chat.
    /// </summary>
    /// <param name="requirement">The requirement of the call, which the allowance covers.</param>
    public static ToolCallApproval AllowedForWholeChat(ToolApprovalRequirement requirement) => new(ToolApprovalDecision.RUN_ALWAYS_IN_THIS_CHAT, null, requirement);

    /// <summary>
    /// A call the user was asked about, and allowed.
    /// </summary>
    /// <param name="decision">How the user allowed it.</param>
    /// <param name="call">The call as the user saw it last.</param>
    /// <param name="wasAdjusted">Whether the user changed the call before allowing it. Then, it runs with the arguments of the changed call.</param>
    public static ToolCallApproval Confirmed(ToolApprovalDecision decision, ProposedToolCall call, bool wasAdjusted) => new(decision, null, call.Requirement, wasAdjusted ? call.ArgumentsJson : null, ConfirmedCall: call);

    /// <summary>
    /// A call the tool refuses, so that there was nothing to ask the user. Nobody decided, hence NONE.
    /// </summary>
    /// <param name="refusal">Why the tool refuses the call.</param>
    public static ToolCallApproval RefusedByTool(ToolCallRefusal refusal) => new(ToolApprovalDecision.NONE, null, Refusal: refusal);
}