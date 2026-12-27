// ReSharper disable NotAccessedPositionalProperty.Global
namespace AIStudio.Provider.Anthropic;

/// <summary>
/// The delta object of a response line.
/// </summary>
/// <param name="Type">The type of the delta.</param>
/// <param name="Text">The text of the delta.</param>
/// <param name="StopReason">Why the model stopped, for the delta at the end of the message.</param>
/// <param name="StopDetails">What Anthropic says about a refusal, for the delta at the end of the message.</param>
public readonly record struct Delta(string Type, string Text, string? StopReason, AnthropicStopDetails? StopDetails);