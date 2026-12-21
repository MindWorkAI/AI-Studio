using AIStudio.Provider;
using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// A collection of a tool plugin: tools which only make sense together, with what users and the model read about them.
/// </summary>
/// <remarks>
/// The minimum confidence and the data security belong to the collection, never to a call: Lua cannot
/// lower them. A collection whose tools use a permission has to state both, and the host assumes
/// neither of them on its own.
/// </remarks>
/// <param name="Key">The key of the collection in the table COLLECTIONS, e.g., employees.</param>
/// <param name="Id">The ID of the collection, the namespace and the key, e.g., acme_hr__employees.</param>
/// <param name="Name">The name users see.</param>
/// <param name="Description">What users read about the collection.</param>
/// <param name="DescriptionForLLM">What the model reads about the collection.</param>
/// <param name="SystemPrompt">The instructions which concern all tools of the collection alike, or an empty text.</param>
/// <param name="MinimumConfidence">The confidence a provider needs at least to get what the tools return, or null when the plugin states none.</param>
/// <param name="DataSecurity">Which providers may get what the tools return, or null when the plugin states none.</param>
/// <param name="ToolKeys">The keys of the tools of the collection, as the plugin lists them.</param>
public sealed record ToolPluginCollection(string Key, string Id, string Name, string Description, string DescriptionForLLM, string SystemPrompt, ConfidenceLevel? MinimumConfidence, DataSourceSecurity? DataSecurity, IReadOnlyList<string> ToolKeys);