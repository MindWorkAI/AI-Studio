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
/// A tool plugin runs from the snapshot of its code only, see PluginCodeSnapshot: the manifest comes
/// from it as well, so what the plugin declares belongs to the hash it is approved by.<br/><br/>
/// Its tools reach the registry through PluginToolSource. Tool plugins are a prototype behind the
/// preview PRE_TOOL_PLUGINS_2026: without it, AI Studio loads them, but offers none of their tools.
/// </remarks>
public sealed class PluginTools(bool isInternal, LuaState state, PluginType type, PluginCodeSnapshot snapshot) : PluginBase(isInternal, state, type)
{
    /// <summary>
    /// The code of the plugin and the hash over all of its files, as they were when the plugin loaded.
    /// </summary>
    /// <remarks>
    /// NONE when the files could not be read; the plugin then has an issue which tells why.
    /// </remarks>
    public PluginCodeSnapshot Snapshot { get; } = snapshot;

    /// <summary>
    /// What the plugin declares beyond the fields every plugin has.
    /// </summary>
    /// <remarks>
    /// A plugin with any issue in its manifest keeps the empty manifest, so that nothing works with
    /// half of what it declares.
    /// </remarks>
    public ToolPluginManifest Manifest { get; private set; } = ToolPluginManifest.NONE;

    /// <summary>
    /// Loads a tool plugin from the snapshot of its files.
    /// </summary>
    /// <remarks>
    /// The code ran once already, read from the disk, so that AI Studio learned the type of the plugin.
    /// Its snapshot has to hold the same plugin.lua: otherwise the file changed in between, and the
    /// plugins load again once it no longer changes. The plugin then runs again, from the snapshot, in
    /// a runtime of its own, and only that runtime counts.
    /// </remarks>
    /// <param name="isInternal">Whether the plugin ships with AI Studio.</param>
    /// <param name="state">The runtime in which the code from the disk ran.</param>
    /// <param name="type">The type of the plugin.</param>
    /// <param name="pluginPath">The plugin directory, or null when the code has no directory.</param>
    /// <param name="code">The code of plugin.lua, as read from the disk.</param>
    /// <param name="getCapabilities">Gets the capabilities, which check the permissions of the manifest; asked only when it declares any.</param>
    /// <param name="cancellationToken">Ends the reading and the running.</param>
    /// <returns>The plugin, with an issue for each reason why it cannot be used.</returns>
    internal static async Task<PluginTools> LoadAsync(bool isInternal, LuaState state, PluginType type, string? pluginPath, string code, Func<ToolPluginCapabilities> getCapabilities, CancellationToken cancellationToken)
    {
        var issues = new List<string>();
        var snapshot = string.IsNullOrWhiteSpace(pluginPath)
            ? PluginCodeSnapshot.FromLuaFiles(new Dictionary<string, string> { [PluginCodeSnapshot.MAIN_FILE] = code }, issues)
            : await PluginCodeSnapshot.ReadAsync(pluginPath, issues, cancellationToken);

        if (issues.Count is 0 && !string.Equals(snapshot.MainCode, code, StringComparison.Ordinal))
            issues.Add(ToolPluginIssues.ChangedWhileLoading());

        if (issues.Count > 0)
            return WithIssues(new PluginTools(isInternal, state, type, PluginCodeSnapshot.NONE), issues);

        var snapshotState = PluginFactory.CreateLuaStateWith(new SnapshotModuleLoader(snapshot));
        try
        {
            await snapshotState.DoStringAsync(snapshot.MainCode, cancellationToken: cancellationToken);
        }
        catch (Exception e) when (e is LuaParseException or LuaRuntimeException)
        {
            snapshotState.Dispose();
            issues.Add(ToolPluginIssues.SnapshotDidNotRun(e.Message));
            return WithIssues(new PluginTools(isInternal, state, type, PluginCodeSnapshot.NONE), issues);
        }
        catch
        {
            snapshotState.Dispose();
            throw;
        }

        // From here on, the plugin is what its snapshot holds:
        state.Dispose();
        var plugin = new PluginTools(isInternal, snapshotState, type, snapshot);
        plugin.ReadManifest(getCapabilities);
        return plugin;
    }

    private static PluginTools WithIssues(PluginTools plugin, List<string> issues)
    {
        plugin.PluginIssues.AddRange(issues);
        return plugin;
    }

    /// <summary>
    /// Reads the manifest; each mistake in it becomes an issue of the plugin.
    /// </summary>
    private void ReadManifest(Func<ToolPluginCapabilities> getCapabilities)
    {
        var issues = new List<string>();
        var manifest = ToolPluginManifestReader.Read(this.State.Environment, getCapabilities, issues);
        this.PluginIssues.AddRange(issues);
        this.Manifest = issues.Count is 0 ? manifest : ToolPluginManifest.NONE;
    }
}