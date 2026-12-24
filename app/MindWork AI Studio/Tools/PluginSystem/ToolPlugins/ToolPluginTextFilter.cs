using System.Diagnostics.CodeAnalysis;

using AIStudio.Tools.Security;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Filters prompt injections out of what tool plugins tell the model and the user about themselves, once per version of a plugin.
/// </summary>
/// <remarks>
/// The descriptions of the tools and the instructions of the collections reach the model with every
/// request, whoever wrote them. The model therefore always gets the filtered version, and the consent
/// shows the user the same one. A plugin nobody filtered yet is not offered.<br/><br/>
/// Nor is one for which the filter could not run. Elsewhere, AI Studio uses content it could not check
/// as it is, since the content belongs to one answer and the user hears about it. The texts of a plugin,
/// however, would reach the model with every request from then on. Such a plugin is filtered again as
/// soon as the plugins load or a setting changes.<br/><br/>
/// The result belongs to the hash of the plugin, so a plugin which did not change is not filtered again
/// when the plugins reload. It is kept in memory only: the next start of the app may bring a better
/// filter.
/// </remarks>
/// <param name="guardService">The prompt injection filter.</param>
public sealed class ToolPluginTextFilter(PromptInjectionGuardService guardService)
{
    /// <summary>
    /// The filtered texts by the hash of the plugin. Replaced as a whole, never changed.
    /// </summary>
    private volatile IReadOnlyDictionary<string, ToolPluginFilteredTexts> textsByHash = new Dictionary<string, ToolPluginFilteredTexts>();

    /// <summary>
    /// Gets the filtered texts of a plugin.
    /// </summary>
    /// <param name="plugin">The plugin.</param>
    /// <param name="texts">The filtered texts, or null when the plugin was not filtered yet.</param>
    /// <returns>True when the plugin was filtered.</returns>
    public bool TryGet(PluginTools plugin, [NotNullWhen(true)] out ToolPluginFilteredTexts? texts) => this.textsByHash.TryGetValue(plugin.Snapshot.Hash, out texts);

    /// <summary>
    /// Filters the plugins which were not filtered yet or for which the filter could not run, and forgets those which are gone.
    /// </summary>
    /// <remarks>
    /// All texts go through the filter in one request, so the user hears at most once about what it
    /// removed. Not made for calls at the same time: ToolPluginCoordinator makes them one after the other.
    /// </remarks>
    /// <param name="plugins">All running tool plugins.</param>
    /// <returns>True when the texts of a plugin are new or were checked now, so that its tools change.</returns>
    public async Task<bool> FilterAsync(IReadOnlyCollection<PluginTools> plugins)
    {
        var previousTexts = this.textsByHash;
        var newTexts = new Dictionary<string, ToolPluginFilteredTexts>(StringComparer.Ordinal);
        var pendingPlugins = new List<PluginTools>();
        foreach (var plugin in plugins.DistinctBy(plugin => plugin.Snapshot.Hash))
        {
            if (previousTexts.TryGetValue(plugin.Snapshot.Hash, out var knownTexts) && knownTexts.WasChecked)
                newTexts[plugin.Snapshot.Hash] = knownTexts;
            else
                pendingPlugins.Add(plugin);
        }

        if (pendingPlugins.Count > 0)
            await this.FilterAsync(pendingPlugins, newTexts);

        this.textsByHash = newTexts;

        // A check which failed once more changes nothing. Reporting it would rebuild the registry, and
        // ToolPluginCoordinator would try again with the change of the settings it then announces:
        return pendingPlugins.Any(plugin => !previousTexts.ContainsKey(plugin.Snapshot.Hash) || newTexts[plugin.Snapshot.Hash].WasChecked);
    }

    private async Task FilterAsync(List<PluginTools> plugins, Dictionary<string, ToolPluginFilteredTexts> newTexts)
    {
        var writtenTexts = new List<PromptInjectionText>();
        foreach (var plugin in plugins)
        {
            var collector = new ToolPluginTextRewriter(plugin.Name, (text, source) =>
            {
                writtenTexts.Add(new PromptInjectionText(text, source));
                return text;
            });

            collector.Rewrite(plugin.Manifest);
        }

        var filteredTexts = await guardService.TrySanitizeAsync(writtenTexts);
        var position = 0;
        foreach (var plugin in plugins)
        {
            // Without an answer, every text stays as it is:
            var writer = new ToolPluginTextRewriter(plugin.Name, (text, _) => filteredTexts is null ? text : filteredTexts[position++]);
            var manifest = writer.Rewrite(plugin.Manifest);
            newTexts[plugin.Snapshot.Hash] = new ToolPluginFilteredTexts(manifest, filteredTexts is not null, writer.ChangedToolKeys, writer.ChangedCollectionKeys, writer.ChangedConnectionKeys, writer.ChangedPermissionKeys);
        }
    }
}