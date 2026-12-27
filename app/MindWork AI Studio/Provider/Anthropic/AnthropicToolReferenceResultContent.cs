namespace AIStudio.Provider.Anthropic;

/// <summary>
/// The result of a call which loaded tools, as references to them.
/// </summary>
/// <remarks>
/// A kind of its own next to AnthropicToolResultContent, because its content is a list of blocks rather than a text.
/// The documentation shows nothing but references in that list and does not say what else may stand there. So any
/// text for the model goes behind the results.
/// </remarks>
public sealed record AnthropicToolReferenceResultContent
{
    public string Type { get; set; } = "tool_result";

    public string ToolUseId { get; set; } = string.Empty;

    public IList<AnthropicToolReference> Content { get; set; } = [];
}