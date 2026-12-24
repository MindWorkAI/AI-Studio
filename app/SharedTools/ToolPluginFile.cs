namespace SharedTools;

/// <summary>
/// A file of a tool plugin, as the hash takes it.
/// </summary>
/// <param name="RelativePath">The path relative to the plugin directory, with forward slashes and in Unicode normalization form C.</param>
/// <param name="FullPath">The absolute path on this computer.</param>
/// <param name="Length">The length in bytes when the file was listed.</param>
public sealed record ToolPluginFile(string RelativePath, string FullPath, long Length)
{
    /// <summary>
    /// Whether the file holds Lua code, which AI Studio keeps in memory and loads as a module.
    /// </summary>
    public bool IsLuaFile => this.RelativePath.EndsWith(".lua", StringComparison.Ordinal);
}