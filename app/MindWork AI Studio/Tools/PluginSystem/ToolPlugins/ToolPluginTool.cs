using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// A tool of a tool plugin, as the plugin declares it.
/// </summary>
/// <remarks>
/// The function Execute of the tool is not part of it: each call runs in a Lua runtime of its own,
/// which finds the function anew.
/// </remarks>
/// <param name="Key">The key of the tool in the table TOOLS, e.g., find_employee.</param>
/// <param name="Id">The ID of the tool, the namespace and the key, e.g., acme_hr__find_employee. It is also the name of its function.</param>
/// <param name="CollectionKey">The key of the collection the tool belongs to.</param>
/// <param name="Title">The title users see.</param>
/// <param name="Description">What users read about the tool.</param>
/// <param name="DescriptionForLLM">What the model reads about the tool.</param>
/// <param name="Confirmation">The sentences which describe a call to the user who confirms it.</param>
/// <param name="Effect">Whether the tool only reads data or changes it as well, as the plugin declares it.</param>
/// <param name="Uses">The keys of the permissions the tool uses.</param>
/// <param name="Timeout">How long a call may take: as the plugin states it, by default ToolPluginLimits.DEFAULT_TIMEOUT, and never longer than ToolPluginLimits.MAXIMUM_TIMEOUT.</param>
/// <param name="Parameters">The arguments the tool takes.</param>
public sealed record ToolPluginTool(string Key, string Id, string CollectionKey, string Title, string Description, string DescriptionForLLM, IReadOnlyList<ToolPluginConfirmationSentence> Confirmation, ToolEffect Effect, IReadOnlyList<string> Uses, TimeSpan Timeout, ToolPluginParameterSchema Parameters);