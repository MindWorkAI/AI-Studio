namespace SharedTools;

/// <summary>
/// The limits for the files of a tool plugin, which AI Studio and the build command tool-plugin-hash both check.
/// </summary>
/// <remarks>
/// Both check them before they read a byte, by the lengths the files had when they were listed, so that
/// a plugin which breaks them costs neither memory nor time. ToolPluginHash.ListFiles stops listing as
/// soon as a plugin has more files than allowed: a folder with millions of files would otherwise take
/// minutes at every start.
/// </remarks>
public static class ToolPluginFileLimits
{
    /// <summary>
    /// How many files a tool plugin may have, of every kind.
    /// </summary>
    public const int MAX_FILES = 256;

    /// <summary>
    /// How many bytes one Lua file of a tool plugin may have.
    /// </summary>
    public const long MAX_LUA_FILE_SIZE = 1024 * 1024;

    /// <summary>
    /// How many bytes all Lua files of a tool plugin may have together.
    /// </summary>
    /// <remarks>
    /// AI Studio keeps them in memory for as long as the plugin is loaded, see PluginCodeSnapshot.
    /// </remarks>
    public const long MAX_LUA_SIZE = 4 * 1024 * 1024;

    /// <summary>
    /// How many bytes all files of a tool plugin may have together, of every kind.
    /// </summary>
    /// <remarks>
    /// AI Studio reads every file for the hash whenever it loads the plugins, e.g., at every start. Lua
    /// reaches no file but its modules, so a plugin has no use for large files anyway.
    /// </remarks>
    public const long MAX_PLUGIN_SIZE = 64 * 1024 * 1024;

    /// <summary>
    /// Checks the sizes of the listed files of a plugin.
    /// </summary>
    /// <param name="files">The files, as ToolPluginHash.ListFiles listed them.</param>
    /// <returns>Every limit the files break; empty when they keep all of them.</returns>
    public static IReadOnlyList<ToolPluginLimitViolation> Check(IReadOnlyList<ToolPluginFile> files)
    {
        var violations = new List<ToolPluginLimitViolation>();
        var pluginSize = files.Sum(file => file.Length);
        if (pluginSize > MAX_PLUGIN_SIZE)
            violations.Add(new ToolPluginLimitViolation(ToolPluginLimitViolationKind.PLUGIN_TOO_LARGE, string.Empty, pluginSize));

        var luaFiles = files.Where(file => file.IsLuaFile).ToList();
        foreach (var file in luaFiles.Where(file => file.Length > MAX_LUA_FILE_SIZE))
            violations.Add(new ToolPluginLimitViolation(ToolPluginLimitViolationKind.LUA_FILE_TOO_LARGE, file.RelativePath, file.Length));

        var luaSize = luaFiles.Sum(file => file.Length);
        if (luaSize > MAX_LUA_SIZE)
            violations.Add(new ToolPluginLimitViolation(ToolPluginLimitViolationKind.LUA_TOO_LARGE, string.Empty, luaSize));

        return violations;
    }
}