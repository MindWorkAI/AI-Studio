using System.Linq.Expressions;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// What an organization decides about tool plugins.
/// </summary>
/// <remarks>
/// Tool plugins are a prototype behind the preview PRE_TOOL_PLUGINS_2026. Without it, configuration
/// plugins may set all of this, but nothing of it has an effect. See ToolPluginTrustRules for how
/// these settings decide whether a tool plugin may be used.
/// </remarks>
public sealed class DataToolPlugins(Expression<Func<Data, DataToolPlugins>>? configSelection = null)
{
    /// <summary>
    /// The default constructor for the JSON deserializer.
    /// </summary>
    public DataToolPlugins() : this(null)
    {
    }

    /// <summary>
    /// Whether users may use tool plugins they installed themselves, once they consented to them.
    /// </summary>
    /// <remarks>
    /// Without it, only tool plugins run which the organization deployed or approved.
    /// </remarks>
    public bool AllowUserInstalledToolPlugins { get; set; } = ManagedConfiguration.Register(configSelection, n => n.AllowUserInstalledToolPlugins, true);

    /// <summary>
    /// The kinds of permissions a tool plugin may have which the user installed, such as SQL.
    /// </summary>
    /// <remarks>
    /// This lists what is allowed, not what is forbidden, so that a kind which a later version of AI
    /// Studio adds is not allowed by itself. It is empty by default, since AI Studio offers no kind
    /// yet. A plugin which the organization deployed or approved may have permissions of every kind.
    /// </remarks>
    public HashSet<string> AllowedPermissionKindsForUserInstalled { get; set; } = ManagedConfiguration.Register(configSelection, n => n.AllowedPermissionKindsForUserInstalled, []);

    /// <summary>
    /// The versions of tool plugins the organization approved.
    /// </summary>
    /// <remarks>
    /// Only a configuration plugin of the organization fills this, see PluginApprovals.
    /// </remarks>
    public IList<DataToolPluginApproval> ApprovedToolPlugins { get; set; } = ManagedConfiguration.Register(configSelection, n => n.ApprovedToolPlugins, []);
}