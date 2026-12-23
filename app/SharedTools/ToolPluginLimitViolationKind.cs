namespace SharedTools;

/// <summary>
/// Which limit of ToolPluginFileLimits the files of a tool plugin break.
/// </summary>
public enum ToolPluginLimitViolationKind
{
    /// <summary>
    /// All files of the plugin together are larger than MAX_PLUGIN_SIZE.
    /// </summary>
    PLUGIN_TOO_LARGE,

    /// <summary>
    /// One Lua file is larger than MAX_LUA_FILE_SIZE.
    /// </summary>
    LUA_FILE_TOO_LARGE,

    /// <summary>
    /// All Lua files of the plugin together are larger than MAX_LUA_SIZE.
    /// </summary>
    LUA_TOO_LARGE,
}