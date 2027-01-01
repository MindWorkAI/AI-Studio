namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// What became of one request of the tool calling loop.
/// </summary>
public enum ToolCallingRequestOutcome
{
    NONE = 0,

    /// <summary>
    /// The model answered with a text and asked for no tool.
    /// </summary>
    ANSWERED,

    /// <summary>
    /// The model asked for tools, with or without a text before.
    /// </summary>
    REQUESTED_TOOLS,

    /// <summary>
    /// The model was done, but wrote no text and asked for no tool it may call.
    /// </summary>
    EMPTY,

    /// <summary>
    /// The provider ended the answer before the model was done with it, see EarlyAnswerEnd.
    /// </summary>
    ENDED_EARLY,

    /// <summary>
    /// The provider called the answer unusable, so none of it counts, although it cost its tokens.
    /// </summary>
    DISCARDED,

    /// <summary>
    /// The request failed, or its stream broke off.
    /// </summary>
    FAILED,

    /// <summary>
    /// The user stopped the run during this request.
    /// </summary>
    STOPPED,
}