namespace AIStudio.Provider.Anthropic;

/// <summary>
/// Whether and how the model may use the tools of a request.
/// </summary>
/// <remarks>
/// AI Studio leaves it out as long as the model may call its tools, since choosing for itself is the default.
/// </remarks>
public sealed record AnthropicToolChoice
{
    /// <summary>
    /// The model sees the tools but may call none of them.
    /// </summary>
    public static readonly AnthropicToolChoice NONE = new() { Type = "none" };

    public string Type { get; set; } = string.Empty;
}