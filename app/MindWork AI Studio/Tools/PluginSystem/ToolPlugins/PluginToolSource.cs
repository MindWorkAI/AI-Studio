using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Supplies the tools and collections of the running tool plugins.
/// </summary>
/// <remarks>
/// The registry gets the tools of every plugin whose texts were filtered, also of one nobody trusts or
/// switched on yet: each tool says itself whether it may be used right now, see
/// PluginToolImplementation. Two kinds of plugins are left out. One which lost its namespace to AI Studio
/// or to another plugin would only get in its way, since both supply tools of the same names or settings. And one whose texts were
/// not filtered yet, or for which the filter could not run, must not reach a model; without the preview,
/// that holds for every plugin.<br/><br/>
/// ToolPluginCoordinator has the registry built again whenever the plugins or their filtered texts change.
/// </remarks>
/// <param name="trustService">Knows the running plugins and whether each of them may be used.</param>
/// <param name="textFilter">Knows the filtered texts of the plugins.</param>
/// <param name="capabilities">The capabilities of the host.</param>
/// <param name="runtime">Runs the calls of the tools.</param>
public sealed class PluginToolSource(ToolPluginTrustService trustService, ToolPluginTextFilter textFilter, ToolPluginCapabilities capabilities, ToolPluginRuntime runtime) : IToolSource
{
    /// <inheritdoc />
    public string SourceName => "plugins";

    /// <inheritdoc />
    public ToolSourceContribution GetContribution()
    {
        var implementations = new List<IToolImplementation>();
        var collections = new List<IToolCollection>();
        foreach (var plugin in trustService.Candidates.Select(candidate => candidate.Plugin))
        {
            if (!this.OwnsItsNamespace(plugin) || !textFilter.TryGet(plugin, out var texts) || !texts.WasChecked)
                continue;

            var toolsByKey = plugin.Manifest.Tools.ToDictionary(tool => tool.Key, StringComparer.Ordinal);
            foreach (var collection in texts.Manifest.Collections)
            {
                implementations.AddRange(collection.ToolKeys.Select(key => new PluginToolImplementation(plugin, toolsByKey[key], texts.Manifest, collection, trustService, capabilities, runtime)));
                collections.Add(new PluginToolCollection(collection, collection.ToolKeys.Select(key => toolsByKey[key].Id).ToList()));
            }
        }

        return new ToolSourceContribution(implementations, implementations.Select(implementation => implementation.GetDefinition()).ToList(), collections);
    }

    private bool OwnsItsNamespace(PluginTools plugin) => trustService.TryGetTrust(plugin, out var trust)
        && trust.BlockReasons.All(reason => reason.Kind is not (ToolPluginBlockReasonKind.NAMESPACE_OF_APP or ToolPluginBlockReasonKind.NAMESPACE_OF_ORGANIZATION or ToolPluginBlockReasonKind.NAMESPACE_CONFLICT));
}