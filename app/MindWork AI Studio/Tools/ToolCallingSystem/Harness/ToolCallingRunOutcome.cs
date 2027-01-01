namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// How a run of the tool calling loop ended.
/// </summary>
public enum ToolCallingRunOutcome
{
    NONE = 0,

    /// <summary>
    /// The model answered. A chart the user sees is an answer as well.
    /// </summary>
    ANSWERED,

    /// <summary>
    /// A tool ended the run, see ToolCallingPolicy.EndingToolIds.
    /// </summary>
    ENDED_BY_TOOL,

    /// <summary>
    /// The caller ended the run before its next request, see ToolCallingPolicy.BeforeRequestAsync.
    /// </summary>
    ENDED_BY_CALLER,

    /// <summary>
    /// The model gave no answer to work with, so a notice stands in its place.
    /// </summary>
    WITHOUT_ANSWER,

    /// <summary>
    /// The provider ended the answer before the model was done with it, see EarlyAnswerEnd.
    /// </summary>
    ENDED_EARLY,

    /// <summary>
    /// A request failed, or an exception left the loop.
    /// </summary>
    FAILED,

    /// <summary>
    /// The user stopped the run, or nobody read its answer any further.
    /// </summary>
    STOPPED,
}