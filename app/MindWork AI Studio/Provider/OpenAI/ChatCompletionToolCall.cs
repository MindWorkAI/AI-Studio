using System.Text.Json;
using System.Text.Json.Serialization;

namespace AIStudio.Provider.OpenAI;

public sealed record ChatCompletionToolCall
{
    public string? Id { get; set; }

    public string? Type { get; set; } = "function";

    public ChatCompletionToolFunction? Function { get; set; }

    /// <summary>
    /// What the provider sent about the call beyond the fields above, by the name of its field.
    /// </summary>
    /// <remarks>
    /// Goes back to the provider unchanged. Google relies on it: from Gemini 3 on, a call carries the signature of the
    /// thinking behind it in "extra_content", and Google refuses the next request when that signature is missing, see
    /// https://docs.cloud.google.com/vertex-ai/generative-ai/docs/thought-signatures, read on 2026-12-27.
    /// </remarks>
    [JsonExtensionData]
    public IDictionary<string, JsonElement> AdditionalMetadata { get; set; } = new Dictionary<string, JsonElement>();
}
