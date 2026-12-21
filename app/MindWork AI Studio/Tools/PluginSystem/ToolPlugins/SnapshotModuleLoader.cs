using System.Text;

using Lua;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Loads the Lua modules of a tool plugin from its code snapshot.
/// </summary>
/// <remarks>
/// It follows PluginLoader: require("lib/helpers") loads lib/helpers.lua from the plugin directory or
/// one of its subdirectories, while a name with .. or an absolute path loads nothing. The snapshot holds
/// the files of the plugin only, so nothing else is within reach anyway, and no module is read from the
/// disk while the plugin runs.<br/><br/>
/// Unlike PluginLoader, it tells upper from lower case and accepts forward slashes only, on every system.
/// PluginLoader asks the file system, which on Windows ignores the case and takes backslashes as well. A
/// tool plugin approved by its hash has to run alike everywhere.
/// </remarks>
/// <param name="snapshot">The snapshot of the plugin.</param>
public sealed class SnapshotModuleLoader(PluginCodeSnapshot snapshot) : ILuaModuleLoader
{
    #region Implementation of ILuaModuleLoader

    /// <inheritdoc />
    public bool Exists(string moduleName) => this.TryGetCode(moduleName, out _);

    /// <inheritdoc />
    public ValueTask<LuaModule> LoadAsync(string moduleName, CancellationToken cancellationToken = default)
    {
        // Lua asks Exists first, and the snapshot never changes:
        if (!this.TryGetCode(moduleName, out var code))
            throw new InvalidOperationException($"The module '{moduleName}' is no Lua file of the plugin.");

        return ValueTask.FromResult(new LuaModule(moduleName, code));
    }

    #endregion

    private bool TryGetCode(string moduleName, out string code)
    {
        code = string.Empty;
        if (string.IsNullOrWhiteSpace(moduleName) || moduleName.Contains("..", StringComparison.Ordinal) || moduleName.Contains('\\') || moduleName.StartsWith('/') || Path.IsPathRooted(moduleName))
            return false;

        return snapshot.TryGetLuaFile($"{moduleName.Normalize(NormalizationForm.FormC)}.lua", out code);
    }
}