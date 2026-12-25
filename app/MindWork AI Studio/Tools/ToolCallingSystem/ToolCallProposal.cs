using System.Diagnostics.CodeAnalysis;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What becomes of a call which needs a confirmation: a question for the user, or a refusal for the model.
/// </summary>
/// <remarks>
/// Always one of the two, see ToolExecutor.ProposeCallAsync.
/// </remarks>
public sealed class ToolCallProposal
{
    private ToolCallProposal(ProposedToolCall? call, ToolCallRefusal? refusal)
    {
        this.Call = call;
        this.Refusal = refusal;
        this.IsRefused = refusal is not null;
    }

    /// <summary>
    /// Whether the tool refuses the call, so that there is nothing to ask the user.
    /// </summary>
    [MemberNotNullWhen(true, nameof(ToolCallProposal.Refusal))]
    [MemberNotNullWhen(false, nameof(ToolCallProposal.Call))]
    public bool IsRefused { get; }

    /// <summary>
    /// The call as the confirmation shows it, or null when the tool refuses it.
    /// </summary>
    public ProposedToolCall? Call { get; }

    /// <summary>
    /// Why the tool refuses the call, or null when the user is to decide.
    /// </summary>
    public ToolCallRefusal? Refusal { get; }

    /// <summary>
    /// A call the user is asked about.
    /// </summary>
    /// <param name="call">The call as the confirmation shows it.</param>
    public static ToolCallProposal ToConfirm(ProposedToolCall call) => new(call, null);

    /// <summary>
    /// A call the tool refuses.
    /// </summary>
    /// <param name="refusal">Why.</param>
    public static ToolCallProposal Refused(ToolCallRefusal refusal) => new(null, refusal);
}