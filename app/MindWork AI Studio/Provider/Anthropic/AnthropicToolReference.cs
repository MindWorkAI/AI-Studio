namespace AIStudio.Provider.Anthropic;

/// <summary>
/// Shows the model a tool of the request which it did not see before, because it was marked as deferred.
/// </summary>
public sealed record AnthropicToolReference
{
    public string Type { get; set; } = "tool_reference";

    public string ToolName { get; set; } = string.Empty;
}