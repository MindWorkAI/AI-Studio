namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// A tool which the model may call in one request, with what it offers there and what runs it.
/// </summary>
/// <param name="Definition">The definition, with the function as the tool offers it in this request.</param>
/// <param name="Implementation">What runs a call of the tool.</param>
public sealed record RunnableTool(ToolDefinition Definition, IToolImplementation Implementation);