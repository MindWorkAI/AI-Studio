namespace AIStudio.Tests.Tools.ToolCalling.Harness;

/// <summary>
/// One tool result which the loop handed back to a ScriptedModel.
/// </summary>
/// <param name="CallId">The ID of the call.</param>
/// <param name="Content">What the model reads.</param>
/// <param name="IsError">Whether the model is told that the call failed.</param>
internal sealed record ScriptedToolResult(string CallId, string Content, bool IsError);