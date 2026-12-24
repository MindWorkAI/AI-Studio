namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// One sentence of the Confirmation of a tool plugin, which describes a call to the user who confirms it.
/// </summary>
/// <remarks>
/// The plugin writes a placeholder as the name of a parameter in braces, e.g., {name}. The template
/// numbers them instead, as ToolCallSentence expects: the host puts in the values, never Lua, and
/// before the user confirms, no code of the plugin runs. Two braces still stand for one brace.
/// </remarks>
/// <param name="Text">The sentence as the plugin wrote it.</param>
/// <param name="Template">The sentence with numbered placeholders, {0}, {1}, and so on.</param>
/// <param name="ParameterNames">The names of the parameters, in the order of their numbers.</param>
public sealed record ToolPluginConfirmationSentence(string Text, string Template, IReadOnlyList<string> ParameterNames);