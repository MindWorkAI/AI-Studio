namespace AIStudio.Tests.Design;

/// <summary>
/// A place of the chat view which broke a rule of Design.md before the rule was checked, and which waits for
/// its rework.
/// </summary>
/// <param name="File">The path of the file, relative to the folder of the app, with forward slashes.</param>
/// <param name="Rule">The ID of the rule, such as W7.</param>
/// <param name="Count">How many times the file breaks the rule; the count only ever goes down.</param>
/// <param name="Rework">The change which is meant to rework the place.</param>
public sealed record KnownDesignBreak(string File, string Rule, int Count, string Rework);