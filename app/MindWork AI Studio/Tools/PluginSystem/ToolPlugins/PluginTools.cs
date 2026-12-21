using Lua;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// A plugin which adds tools the AI may call.
/// </summary>
/// <remarks>
/// Organizations keep data which no tool of the app knows how to reach: a lookup table, an internal
/// directory, a database of their own. A tool plugin brings the tools for it, grouped into
/// collections, and runs each call in Lua. What it declares beyond the fields every plugin has is its
/// manifest, see ToolPluginManifestReader.<br/><br/>
/// Tool plugins are a prototype behind the preview PRE_TOOL_PLUGINS_2026. For now, AI Studio reads
/// their manifest, but offers none of their tools yet.
/// </remarks>
public sealed class PluginTools(bool isInternal, LuaState state, PluginType type) : PluginBase(isInternal, state, type)
{
    /// <summary>
    /// What the plugin declares beyond the fields every plugin has.
    /// </summary>
    /// <remarks>
    /// A plugin with any issue in its manifest keeps the empty manifest, so that nothing works with
    /// half of what it declares.
    /// </remarks>
    public ToolPluginManifest Manifest { get; private set; } = ToolPluginManifest.NONE;

    /// <summary>
    /// Reads the manifest; each mistake in it becomes an issue of the plugin.
    /// </summary>
    public void TryLoad()
    {
        var issues = new List<string>();
        var manifest = ToolPluginManifestReader.Read(this.State.Environment, issues);
        this.PluginIssues.AddRange(issues);
        this.Manifest = issues.Count is 0 ? manifest : ToolPluginManifest.NONE;
    }
}