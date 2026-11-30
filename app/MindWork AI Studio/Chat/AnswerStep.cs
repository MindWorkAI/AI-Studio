using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Chat;

/// <summary>
/// One part of an answer as it came about, see ContentBlockComponent.Flow: a step of thinking, a tool call,
/// or, when neither is set, a part of the text, given by where it starts and ends in the text of the answer.
/// </summary>
/// <param name="Thinking">The step of thinking, or null.</param>
/// <param name="ToolCall">The tool call, or null.</param>
/// <param name="TextStart">Where the part of the text starts in the text of the answer.</param>
/// <param name="TextEnd">Where the part of the text ends in the text of the answer.</param>
internal readonly record struct AnswerStep(ThinkingStep? Thinking, ToolInvocationTrace? ToolCall, int TextStart, int TextEnd);