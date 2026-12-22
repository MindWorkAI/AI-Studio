namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// How one round of a tool calling conversation ended.
/// </summary>
/// <remarks>
/// A round which stops early looks like a finished one unless somebody asks why it stopped: the
/// text written so far is on screen, and nothing else says that more was coming. Every adapter
/// therefore states the end of its round, read off what its stream said, and the loop acts on it.
/// </remarks>
public enum ToolCallingRoundEnd
{
    /// <summary>
    /// The model finished the round: it answered, asked for tools, or the provider ended it on
    /// purpose, e.g. with a content filter.
    /// </summary>
    COMPLETE = 0,

    /// <summary>
    /// The model reached its limit of output tokens in the middle of the round.
    /// </summary>
    TOKEN_LIMIT,

    /// <summary>
    /// The stream ended before the model finished, without any error, e.g. because a proxy closed
    /// a connection which had been quiet for too long.
    /// </summary>
    CUT_OFF,
}