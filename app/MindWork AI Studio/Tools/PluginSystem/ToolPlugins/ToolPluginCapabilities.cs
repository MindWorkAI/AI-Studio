using System.Diagnostics.CodeAnalysis;

using AIStudio.Settings;
using AIStudio.Tools.ToolCallingSystem;

using Lua;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// The capabilities this version of AI Studio offers tool plugins, found by their kind.
/// </summary>
/// <remarks>
/// A permission of a kind nobody provides keeps its plugin from being used: the plugin was written
/// for a newer version of AI Studio. For now, no capability is registered.
/// </remarks>
/// <param name="capabilities">All registered capabilities. Two of the same kind are a mistake in Program.cs and throw.</param>
public sealed class ToolPluginCapabilities(IEnumerable<IToolPluginCapability> capabilities)
{
    private readonly Dictionary<string, IToolPluginCapability> capabilitiesByKind = capabilities.ToDictionary(capability => capability.Kind, StringComparer.Ordinal);

    /// <summary>
    /// Finds the capability which provides a kind of permission.
    /// </summary>
    /// <param name="kind">The kind, compared exactly.</param>
    /// <param name="capability">The capability, or null when this version of AI Studio has none.</param>
    /// <returns>True when there is one.</returns>
    public bool TryGet(string kind, [NotNullWhen(true)] out IToolPluginCapability? capability) => this.capabilitiesByKind.TryGetValue(kind, out capability);

    /// <summary>
    /// Where the arguments of a call of a tool go: as far as the most open of its permissions lets them.
    /// </summary>
    /// <param name="permissions">The permissions the tool uses, see ToolPluginManifest.GetUsedPermissions.</param>
    /// <returns>NONE for a tool which uses no permission, since Lua itself reaches nothing.</returns>
    public ToolOutboundData GetOutboundData(IEnumerable<ToolPluginPermission> permissions) => permissions
        .Select(permission => this.GetRequired(permission.Kind).GetOutboundData(permission))
        .DefaultIfEmpty(ToolOutboundData.NONE)
        .Max();

    /// <summary>
    /// Describes a permission to the user who decides about its plugin.
    /// </summary>
    /// <param name="permission">The permission.</param>
    /// <param name="manifest">The manifest of the plugin, which knows the connection the permission names.</param>
    /// <returns>The lines of the description: only facts, never the words of the plugin.</returns>
    public IReadOnlyList<string> DescribeForConsent(ToolPluginPermission permission, ToolPluginManifest manifest) => this.GetRequired(permission.Kind).DescribeForConsent(permission, manifest.Connections.FirstOrDefault(connection => string.Equals(connection.Key, permission.ConnectionKey, StringComparison.Ordinal)));

    /// <summary>
    /// Asks the capability of a permission whether a plugin of this origin may have it.
    /// </summary>
    /// <param name="permission">The permission.</param>
    /// <param name="source">Who vouches for the plugin.</param>
    /// <param name="settings">The settings, with the policy of the organization.</param>
    /// <returns>Why the permission is not allowed, or null when it is.</returns>
    public string? CheckPolicy(ToolPluginPermission permission, ToolPluginTrustSource source, SettingsManager settings) => this.GetRequired(permission.Kind).CheckPolicy(permission, source, settings);

    /// <summary>
    /// Adds the functions a call may use to its ctx, once for each kind among its permissions.
    /// </summary>
    /// <param name="ctx">The table ctx of the call.</param>
    /// <param name="scope">The scope of the call.</param>
    public void Inject(LuaTable ctx, ToolPluginCallScope scope)
    {
        foreach (var kind in scope.Permissions.Select(permission => permission.Kind).Distinct(StringComparer.Ordinal))
            this.GetRequired(kind).Inject(ctx, scope);
    }

    private IToolPluginCapability GetRequired(string kind) => this.TryGet(kind, out var capability)
        ? capability
        : throw new InvalidOperationException($"No capability provides the kind '{kind}', although a permission of it was read.");
}