namespace SharedTools;

/// <summary>
/// One limit which the files of a tool plugin break, see ToolPluginFileLimits.
/// </summary>
/// <param name="Kind">Which limit the files break.</param>
/// <param name="RelativePath">The path of the file which breaks it, relative to the plugin directory; empty when the files break it together.</param>
/// <param name="Size">The size in bytes which breaks the limit.</param>
public sealed record ToolPluginLimitViolation(ToolPluginLimitViolationKind Kind, string RelativePath, long Size)
{
    /// <summary>
    /// Describes the violation in English, for the build command tool-plugin-hash.
    /// </summary>
    /// <remarks>
    /// AI Studio describes it in the language of the user instead, see ToolPluginIssues.
    /// </remarks>
    public string Describe() => this.Kind switch
    {
        ToolPluginLimitViolationKind.PLUGIN_TOO_LARGE => $"The files of the plugin take {this.Size} bytes together, more than the {ToolPluginFileLimits.MAX_PLUGIN_SIZE} bytes allowed.",
        ToolPluginLimitViolationKind.LUA_FILE_TOO_LARGE => $"The Lua file '{this.RelativePath}' takes {this.Size} bytes, more than the {ToolPluginFileLimits.MAX_LUA_FILE_SIZE} bytes allowed.",
        ToolPluginLimitViolationKind.LUA_TOO_LARGE => $"The Lua files of the plugin take {this.Size} bytes together, more than the {ToolPluginFileLimits.MAX_LUA_SIZE} bytes allowed.",

        _ => $"The files of the plugin break the limit {this.Kind}.",
    };
}