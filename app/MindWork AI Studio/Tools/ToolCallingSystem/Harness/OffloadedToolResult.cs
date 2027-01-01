namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// Where a tool result is now, and what the model still sees of it, see IToolResultOffloader.
/// </summary>
/// <param name="Id">The ID under which the model finds the whole result.</param>
/// <param name="ShownCharacters">How many characters of its beginning the model reads at most.</param>
/// <param name="ReadingHint">How the model reads the rest, as one or more whole sentences in English.</param>
public sealed record OffloadedToolResult(string Id, int ShownCharacters, string ReadingHint);