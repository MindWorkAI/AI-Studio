namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// How far a running tool has got, for the user who waits for it.
/// </summary>
/// <param name="Phase">What the tool does right now, in the language of the user.</param>
/// <param name="Share">The share of this phase which is done, from 0 to 1, or null when nobody knows it.</param>
public readonly record struct ToolProgress(string Phase, double? Share = null);