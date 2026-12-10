using System.Text.Json.Serialization;

namespace AIStudio.Provider.LiteLLM;

/// <summary>
/// One model as a LiteLLM proxy lists it.
/// </summary>
/// <remarks>
/// A proxy of a recent version states the window of each model it serves, taken from its own model
/// catalog or from what its operator wrote into the configuration. Its documentation still shows the
/// bare OpenAI answer of this route, so an older proxy sends no window, and it stays unknown there.
/// The shared OpenAI-compatible record is read by a dozen providers, and a field only a few of them
/// send has no business in it, which is why this provider brings a data model of its own.
/// </remarks>
/// <param name="Id">The model's ID.</param>
/// <param name="ContextWindowTokens">How much the model reads in one conversation, in tokens, where the proxy says.</param>
/// <param name="Mode">What the proxy serves the model for, e.g., "chat" or "embedding", where it says.</param>
public readonly record struct LiteLLMModel(string Id, [property: JsonPropertyName("max_input_tokens")] int? ContextWindowTokens, string? Mode)
{
    /// <summary>
    /// The kind of model the proxy states, or null where it states none we know.
    /// </summary>
    /// <remarks>
    /// The proxy knows what it serves a model for: its operator wrote it into the configuration, or
    /// its model catalog knows the model. A name cannot say that much, least of all the names an
    /// organization gives its own deployments, such as "test/Qwen/Qwen3-Embedding-0.6B-Einstein".
    /// Where the proxy is silent, or names a mode we do not know, the rules decide by the name as
    /// for every other provider.
    ///
    /// LiteLLM's "completion" means the completions route of the era before chat, which a chat
    /// request does not reach. Its "responses" means a model it serves through the Responses API,
    /// which the proxy bridges to chat completions.
    /// </remarks>
    [JsonIgnore]
    public ModelKind? StatedKind => this.Mode?.Trim().ToLowerInvariant() switch
    {
        "chat" or "responses" => ModelKind.CHAT,
        "completion" => ModelKind.TEXT_COMPLETION,
        "embedding" => ModelKind.EMBEDDING,
        "rerank" => ModelKind.RERANKING,
        "image_generation" or "image_edit" => ModelKind.IMAGE_GENERATION,
        "video_generation" => ModelKind.VIDEO_GENERATION,
        "audio_transcription" => ModelKind.TRANSCRIPTION,
        "audio_speech" => ModelKind.SPEECH_SYNTHESIS,
        "realtime" => ModelKind.REALTIME,
        "ocr" => ModelKind.OCR,
        "moderation" => ModelKind.MODERATION,
        _ => null,
    };
}