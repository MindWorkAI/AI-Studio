namespace AIStudio.Provider.Reasoning.Dialects;

/// <summary>
/// The "enable_thinking" switch Qwen introduced and other servers took over.
/// </summary>
/// <remarks>
/// It is accepted at the top level and inside "chat_template_kwargs", because it is really an
/// argument to the chat template rather than to the API -- which is also why two other dialects ask
/// this one about their own kwargs object instead of repeating its keys. Since Qwen 4, the template
/// also takes a "reasoning_effort", whose "off" means the same as switching thinking off. That key is
/// read inside the kwargs only: at the top level, it is the effort of the API, which a dialect of
/// its own reads.
/// </remarks>
public sealed class QwenThinkingDialect : IReasoningDialect
{
    /// <inheritdoc />
    public ReasoningDialect Dialect => ReasoningDialect.QWEN_THINKING;

    /// <inheritdoc />
    public ReasoningConfigurationState Detect(IDictionary<string, object> parameters) => In(parameters);

    /// <summary>
    /// Reads the switch out of the top-level parameter object.
    /// </summary>
    /// <param name="parameters">The object to look in.</param>
    /// <returns>What it says.</returns>
    public static ReasoningConfigurationState In(IDictionary<string, object> parameters)
    {
        var states = new List<ReasoningConfigurationState>();

        if (ReasoningParameters.TryGet(parameters, "enable_thinking", out var enableThinking))
            states.Add(ReasoningParameters.LevelOf(enableThinking));

        if (ReasoningParameters.TryGet(parameters, "chat_template_kwargs", out var chatTemplateKwargs) &&
            chatTemplateKwargs is IDictionary<string, object> chatTemplateKwargsObject)
            states.Add(InTemplateArguments(chatTemplateKwargsObject));

        return ReasoningParameters.Merge(states);
    }

    /// <summary>
    /// Reads the switch and the effort out of a "chat_template_kwargs" object.
    /// </summary>
    /// <param name="chatTemplateKwargs">The kwargs object to look in.</param>
    /// <returns>What it says.</returns>
    public static ReasoningConfigurationState InTemplateArguments(IDictionary<string, object> chatTemplateKwargs)
    {
        var states = new List<ReasoningConfigurationState>();

        if (ReasoningParameters.TryGet(chatTemplateKwargs, "enable_thinking", out var enableThinking))
            states.Add(ReasoningParameters.LevelOf(enableThinking));

        if (ReasoningParameters.TryGet(chatTemplateKwargs, "reasoning_effort", out var reasoningEffort))
            states.Add(ReasoningParameters.LevelOf(reasoningEffort));

        return ReasoningParameters.Merge(states);
    }
}