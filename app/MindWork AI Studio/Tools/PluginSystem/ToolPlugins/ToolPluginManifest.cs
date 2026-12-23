namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Everything a tool plugin declares beyond the fields every plugin has.
/// </summary>
/// <remarks>
/// The manifest holds data only, never a Lua function: each call of a tool runs in a Lua runtime of
/// its own, see PluginTools. The lists are sorted by their keys, so that the texts a model reads come
/// in the same order with every request.
/// </remarks>
/// <param name="Namespace">The namespace of the plugin, the prefix of the names of its tools and collections.</param>
/// <param name="Connections">What users enter for the plugin, such as a server and its credentials.</param>
/// <param name="Permissions">What the plugin may reach beyond Lua.</param>
/// <param name="Collections">The collections of the plugin.</param>
/// <param name="Tools">The tools of the plugin.</param>
public sealed record ToolPluginManifest(string Namespace, IReadOnlyList<ToolPluginConnection> Connections, IReadOnlyList<ToolPluginPermission> Permissions, IReadOnlyList<ToolPluginCollection> Collections, IReadOnlyList<ToolPluginTool> Tools)
{
    /// <summary>
    /// The manifest of a plugin which was not read, or could not be read.
    /// </summary>
    public static readonly ToolPluginManifest NONE = new(string.Empty, [], [], [], []);

    /// <summary>
    /// The permissions as the plugin wrote them, as a JSON object with sorted keys: the key of each permission, then its fields.
    /// </summary>
    /// <remarks>
    /// It holds every field, also those only the capability of a permission understands, so that two
    /// versions of a plugin can be compared without knowing any capability, see ToolPluginConsent.
    /// </remarks>
    public string PermissionsJson { get; init; } = "{}";

    /// <summary>
    /// The permissions a tool names in Uses, the only ones its calls may use.
    /// </summary>
    /// <param name="tool">A tool of this manifest.</param>
    public IReadOnlyList<ToolPluginPermission> GetUsedPermissions(ToolPluginTool tool) => this.Permissions.Where(permission => tool.Uses.Contains(permission.Key, StringComparer.Ordinal)).ToList();
}