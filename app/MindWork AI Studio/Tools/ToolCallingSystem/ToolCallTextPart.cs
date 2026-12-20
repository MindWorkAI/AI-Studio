namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// A piece of the text of a tool call description: words of the app, or a value set apart from them.
/// </summary>
/// <param name="Text">The text of the piece.</param>
/// <param name="IsValue">Whether the piece is a value, such as a query, which the confirmation sets apart.</param>
public readonly record struct ToolCallTextPart(string Text, bool IsValue);