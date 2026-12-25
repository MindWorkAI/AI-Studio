namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// A tool call which waits until the user confirms or declines it.
/// </summary>
/// <remarks>
/// The tool calling loop puts it on the assistant message, see ContentText.PendingToolApproval, and
/// waits for the answer; the component ToolCallApproval shows it and passes on what the user clicked. Never
/// stored: after a restart, the request it belongs to is gone as well.<br/><br/>
/// Before answering, the user may change the call where its tool allows it, see AdjustAsync. The answer
/// then counts for the call as changed, and the loop runs it so.
/// </remarks>
public sealed class ToolApprovalRequest
{
    private readonly TaskCompletionSource<ToolApprovalDecision> decision = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private ProposedToolCall call = null!;

    public required string ToolName { get; init; }

    public required string ToolIcon { get; init; }

    /// <summary>
    /// The call as it runs once the user confirms it: as the model sent it, or as the user changed it.
    /// </summary>
    public required ProposedToolCall Call
    {
        get => this.call;
        init => this.call = value;
    }

    /// <summary>
    /// What the call is about to do, in sentences, see IToolImplementation.DescribeCallAsync.
    /// </summary>
    public ToolCallDescription Description => this.Call.Description;

    /// <summary>
    /// Prepares the changed arguments of the call for the confirmation, with a new description, or says why the tool refuses them; null when the call cannot change.
    /// </summary>
    /// <remarks>
    /// The loop sets it, since only it knows the tool, the chat, and the token of the request, see
    /// ToolCallingLoopContext.ApproveToolCallAsync.
    /// </remarks>
    public Func<string, Task<ToolCallProposal>>? ProposeChangedCallAsync { private get; init; }

    /// <summary>
    /// Whether the user changed the call before answering.
    /// </summary>
    public bool WasAdjusted { get; private set; }

    /// <summary>
    /// What the settings say about confirming tool calls, as the request of the call read them.
    /// </summary>
    public required ToolApprovalPolicy Policy { private get; init; }

    /// <summary>
    /// Whether the user may allow the tool for the rest of the chat, see ToolApprovalRules.MayApproveForWholeChat.
    /// </summary>
    /// <remarks>
    /// Follows the call as it stands now, since a change may raise it: writing a file into another folder may
    /// overwrite one there.
    /// </remarks>
    public bool MayApproveForWholeChat => ToolApprovalRules.MayApproveForWholeChat(this.Policy, this.Call.Requirement);

    /// <summary>
    /// Whether the call asks whatever the settings say, see ToolApprovalRequirement.
    /// </summary>
    /// <remarks>
    /// The request then tells the user so: they may have chosen never to be asked.
    /// </remarks>
    public bool AsksInEveryMode => this.Call.Requirement is not ToolApprovalRequirement.BY_MODE;

    /// <summary>
    /// Whether the call asks although the user may have allowed the tool for the chat, see ToolApprovalRequirement.EVERY_CALL.
    /// </summary>
    /// <remarks>
    /// The request then tells the user so, or the question would seem to have forgotten the allowance.
    /// </remarks>
    public bool AsksEveryTime => this.Call.Requirement is ToolApprovalRequirement.EVERY_CALL;

    /// <summary>
    /// Whether the user answered already.
    /// </summary>
    public bool IsAnswered => this.decision.Task.IsCompleted;

    /// <summary>
    /// Changes the call as the user chose, such as another folder to search, see Call.Adjustment.
    /// </summary>
    /// <remarks>
    /// The call changes only once the tool accepted the choice and described the changed call. An answer
    /// given meanwhile counts for the call as the user saw it, so the change is dropped then. Throws an
    /// OperationCanceledException when the request is stopped meanwhile.
    /// </remarks>
    /// <param name="choice">What the user chose, such as the full path of a folder.</param>
    /// <returns>Why the call could not change, for the user, or null when it changed or nothing was to change.</returns>
    public async Task<string?> AdjustAsync(string choice)
    {
        if (this.IsAnswered || this.Call.Adjustment is not { } adjustment || this.ProposeChangedCallAsync is null)
            return null;

        var result = await adjustment.ApplyAsync(choice);
        if (result.RefusalMessage is { } refusalMessage)
            return refusalMessage;

        if (result.ArgumentsJson is not { } argumentsJson)
            return null;

        var proposal = await this.ProposeChangedCallAsync(argumentsJson);
        if (this.IsAnswered)
            return null;

        // The user can still confirm the call as it was, so they learn why the change does not work:
        if (proposal.IsRefused)
            return proposal.Refusal.Message;

        this.call = proposal.Call;
        this.WasAdjusted = true;
        return null;
    }

    /// <summary>
    /// Passes on what the user decided. Only the first answer counts.
    /// </summary>
    /// <param name="answer">The decision of the user.</param>
    public void Answer(ToolApprovalDecision answer)
    {
        // An allowance the organization does not permit counts as a single confirmation:
        if (answer is ToolApprovalDecision.RUN_ALWAYS_IN_THIS_CHAT && !this.MayApproveForWholeChat)
            answer = ToolApprovalDecision.RUN;

        this.decision.TrySetResult(answer);
    }

    /// <summary>
    /// Waits for the decision of the user.
    /// </summary>
    /// <param name="token">Ends the wait, e.g., when the user stops the request.</param>
    /// <returns>The decision.</returns>
    public Task<ToolApprovalDecision> WaitAsync(CancellationToken token) => this.decision.Task.WaitAsync(token);
}