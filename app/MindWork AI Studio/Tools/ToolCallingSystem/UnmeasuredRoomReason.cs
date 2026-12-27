namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Why nobody knows the room a running answer has left in the context window of its model, see ContextWindowRoom.
/// </summary>
public enum UnmeasuredRoomReason
{
    /// <summary>
    /// The call has no provider, so there is no model whose window could be measured.
    /// </summary>
    NO_PROVIDER,

    /// <summary>
    /// Nobody stated the context window of the model: neither the model knowledge of AI Studio, nor the model list of
    /// the provider, nor the settings of the provider.
    /// </summary>
    UNKNOWN_CONTEXT_WINDOW,

    /// <summary>
    /// The conversation could not be counted, e.g., because the tokenizer did not answer or a stop took the thread apart.
    /// </summary>
    NOT_COUNTED,
}