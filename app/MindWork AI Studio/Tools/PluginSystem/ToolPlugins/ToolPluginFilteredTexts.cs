namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// One version of a tool plugin as the model may see it: after the prompt injection filter went over its texts.
/// </summary>
/// <param name="Manifest">The manifest with the filtered texts. Everything else in it is as the plugin declares it.</param>
/// <param name="WasChecked">Whether the filter ran. Without it, the texts are used as they are, as everywhere in AI Studio, and are checked again with the next reload.</param>
/// <param name="ChangedToolKeys">The keys of the tools with a text the filter changed.</param>
/// <param name="ChangedCollectionKeys">The keys of the collections with a text the filter changed.</param>
public sealed record ToolPluginFilteredTexts(ToolPluginManifest Manifest, bool WasChecked, IReadOnlySet<string> ChangedToolKeys, IReadOnlySet<string> ChangedCollectionKeys)
{
    /// <summary>
    /// Whether the filter changed any text of the plugin.
    /// </summary>
    public bool HasFindings => this.ChangedToolKeys.Count > 0 || this.ChangedCollectionKeys.Count > 0;

    /// <summary>
    /// The names of the collections and the titles of the tools with a text the filter changed, for the user.
    /// </summary>
    public IEnumerable<string> ChangedNames => this.Manifest.Collections.Where(collection => this.ChangedCollectionKeys.Contains(collection.Key)).Select(collection => collection.Name)
        .Concat(this.Manifest.Tools.Where(tool => this.ChangedToolKeys.Contains(tool.Key)).Select(tool => tool.Title));
}