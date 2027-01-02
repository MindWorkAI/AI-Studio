namespace AIStudio.Agents.Runtime;

/// <summary>
/// A question of an agent team to the user.
/// </summary>
/// <param name="Text">The question.</param>
/// <param name="Options">Answers to choose from, at least two of them, or none at all. The user may always write an answer of their own.</param>
public sealed record AgentQuestion(string Text, IReadOnlyList<string> Options);