using AIStudio.Provider;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows below an answer that its provider ended it before the model was done, and why, see EarlyAnswerEnd.
/// </summary>
public partial class EarlyAnswerEndNotice : MSGComponentBase
{
    /// <summary>
    /// Why the answer ended early.
    /// </summary>
    [Parameter, EditorRequired]
    public EarlyAnswerEnd EarlyEnd { get; set; } = new();

    /// <summary>
    /// Whether anything of the answer is left to read.
    /// </summary>
    [Parameter]
    public bool HasText { get; set; }

    /// <summary>
    /// Red when there is no answer, and orange when a part of it is there, like the notices about declined tools.
    /// </summary>
    /// <remarks>
    /// The text above a refusal comes from before the tools ran, and is no answer either.
    /// </remarks>
    private Severity Severity => this.HasText && this.EarlyEnd.Reason is not EarlyAnswerEndReason.REFUSAL ? Severity.Warning : Severity.Error;
}