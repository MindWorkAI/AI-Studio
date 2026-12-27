using System.Text.Json;
using System.Text.Json.Serialization;

namespace AIStudio.Provider.Anthropic;

/// <summary>
/// A tool as the Anthropic messages API expects it.
/// </summary>
/// <remarks>
/// Anthropic names the schema field input schema, where the chat completions and responses APIs
/// call it parameters. The description is the plain one, without their nesting.
/// </remarks>
public sealed record AnthropicTool
{
    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public bool Strict { get; set; }

    public JsonElement InputSchema { get; set; }

    /// <summary>
    /// Whether the model sees the tool only once the result of another tool refers to it.
    /// </summary>
    /// <remarks>
    /// Only sent when true, so that a request without such tools stays as it was before they existed. Models
    /// before Claude 4.5 do not know the field, see ToolLoading.
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool DeferLoading { get; set; }
}