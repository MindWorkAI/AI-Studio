using System.Text.Json.Serialization;

namespace AIStudio.Provider.Anthropic;

/// <summary>
/// The Anthropic chat request model.
/// </summary>
/// <param name="Model">Which model to use for chat completion.</param>
/// <param name="Messages">The chat messages.</param>
/// <param name="MaxTokens">The maximum number of tokens to generate.</param>
/// <param name="Stream">Whether to stream the chat completion.</param>
/// <param name="System">The system prompt for the chat completion.</param>
/// <remarks>
/// Not readonly, so that its properties can be settable: the source generation of System.Text.Json refuses to
/// write extension data which is init-only.
/// </remarks>
public record struct ChatRequest(
    string Model,
    IList<IMessageBase> Messages,
    int MaxTokens,
    bool Stream,
    string System
)
{
    /// <summary>
    /// The tools of the conversation, or null when it has none.
    /// </summary>
    /// <remarks>
    /// Omitted from the request when null: sending an empty list is not the same as sending no
    /// tools at all. The final round of a tool conversation still sends its tools, see <see cref="ToolChoice"/>.
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IList<AnthropicTool>? Tools { get; set; }

    /// <summary>
    /// Whether the model may call the tools, or null to leave that to the model.
    /// </summary>
    /// <remarks>
    /// The way to forbid tool calls in a running conversation: newer models check the thinking of earlier
    /// rounds against the tools it came with, but not against this choice. It only goes along with tools.
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AnthropicToolChoice? ToolChoice { get; set; }

    //
    // Attention: The "required" modifier is not supported for [JsonExtensionData], and neither is init: the source
    // generation of System.Text.Json refuses to write the request at all then.
    //
    [JsonExtensionData]
    public IDictionary<string, object> AdditionalApiParameters { get; set; } = new Dictionary<string, object>();
}
