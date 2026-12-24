using System.Diagnostics.CodeAnalysis;

using AIStudio.Settings;
using AIStudio.Tools.ToolCallingSystem;

using Lua;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Something the host lets tool plugins do beyond Lua, such as querying a database.
/// </summary>
/// <remarks>
/// Lua itself has no way out. A capability is the only one, and the only place where its limits are
/// enforced: a plugin declares permissions of the kind of the capability, users or their organization
/// consent to exactly these, and the capability allows nothing else while a tool runs.<br/><br/>
/// A capability is registered as a singleton in Program.cs and found by its kind, see
/// ToolPluginCapabilities. It serves many calls at once, so it keeps nothing of a call in its fields.
/// </remarks>
public interface IToolPluginCapability
{
    /// <summary>
    /// The kind of the permissions this capability provides, as plugins write it, such as SQL.
    /// </summary>
    public string Kind { get; }

    /// <summary>
    /// Reads a permission a plugin declares.
    /// </summary>
    /// <remarks>
    /// The capability reads everything in the table except Kind, and refuses a field it does not
    /// know: a mistyped limit must not go unnoticed. The host checks afterward whether the
    /// plugin declares the connection the permission names.
    /// </remarks>
    /// <param name="key">The key of the permission in the table PERMISSIONS, e.g., hr_read.</param>
    /// <param name="table">The table of the permission.</param>
    /// <param name="permission">The permission, or null when it could not be read.</param>
    /// <param name="issue">What is wrong with the permission and how to correct it, for the author of the plugin; empty when it could be read.</param>
    /// <returns>True when the permission could be read.</returns>
    public bool TryParsePermission(string key, LuaTable table, [NotNullWhen(true)] out ToolPluginPermission? permission, out string issue);

    /// <summary>
    /// Where the arguments of a call go which uses the permission.
    /// </summary>
    /// <param name="permission">A permission of this kind.</param>
    public ToolOutboundData GetOutboundData(ToolPluginPermission permission);

    /// <summary>
    /// Describes a permission to the user who decides about the plugin.
    /// </summary>
    /// <remarks>
    /// Only facts the host knows, never the words of the plugin: its Justification is shown
    /// apart, as a statement of the author.
    /// </remarks>
    /// <param name="permission">A permission of this kind.</param>
    /// <param name="connection">The connection the permission names, or null when it names none.</param>
    /// <returns>The lines of the description.</returns>
    public IReadOnlyList<string> DescribeForConsent(ToolPluginPermission permission, ToolPluginConnection? connection);

    /// <summary>
    /// Checks whether a plugin of this origin may have the permission at all.
    /// </summary>
    /// <param name="permission">A permission of this kind.</param>
    /// <param name="source">Who vouches for the plugin.</param>
    /// <param name="settings">The settings, with the policy of the organization.</param>
    /// <returns>Why the permission is not allowed, or null when it is.</returns>
    public string? CheckPolicy(ToolPluginPermission permission, ToolPluginTrustSource source, SettingsManager settings);

    /// <summary>
    /// Adds the functions of this capability to ctx, for one call.
    /// </summary>
    /// <remarks>
    /// The host calls this once per call, and only when the tool uses a permission of this kind.
    /// The functions accept only the permissions in ToolPluginCallScope.Permissions. They run with
    /// the token of the scope, never hand a secret to Lua, and refuse a call through
    /// ToolPluginCallScope.Refuse before they throw, so that the plugin cannot catch the refusal.
    /// </remarks>
    /// <param name="ctx">The table ctx of the call.</param>
    /// <param name="scope">The scope of the call.</param>
    public void Inject(LuaTable ctx, ToolPluginCallScope scope);
}