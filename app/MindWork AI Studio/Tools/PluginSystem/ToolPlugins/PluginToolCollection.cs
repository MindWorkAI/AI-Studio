using AIStudio.Provider;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// One collection of a tool plugin, as the tool system sees it.
/// </summary>
/// <param name="collection">The collection with its filtered texts.</param>
/// <param name="toolIds">The IDs of its tools, in the order the plugin lists them.</param>
public sealed class PluginToolCollection(ToolPluginCollection collection, IReadOnlyList<string> toolIds) : IToolCollection
{
    /// <inheritdoc />
    public ToolCollectionDefinition GetDefinition() => new()
    {
        Id = collection.Id,
        ToolIds = toolIds,
        MinimumProviderConfidence = collection.MinimumConfidence ?? ConfidenceLevel.NONE,
        DescriptionForLLM = collection.DescriptionForLLM,
        SystemPromptInstructions = collection.SystemPrompt,
    };

    // The same icon as the tools, and for the same reason, see PluginToolImplementation.Icon:
    public string Icon => AppIcons.TOOL;

    /// <inheritdoc />
    public string GetDisplayName() => collection.Name;

    /// <inheritdoc />
    public string GetDescription() => collection.Description;
}