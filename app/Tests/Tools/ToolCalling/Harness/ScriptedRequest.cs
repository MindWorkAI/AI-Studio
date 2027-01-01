namespace AIStudio.Tests.Tools.ToolCalling.Harness;

/// <summary>
/// One request which the loop made to a ScriptedModel.
/// </summary>
/// <param name="Number">The number of the request, starting at 1.</param>
/// <param name="Instruction">What the loop told the model for its last round, or null before that.</param>
/// <param name="MayCallTools">Whether the model may call tools.</param>
internal sealed record ScriptedRequest(int Number, string? Instruction, bool MayCallTools);