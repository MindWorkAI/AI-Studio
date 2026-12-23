namespace AIStudio.Settings.DataModel;

/// <summary>
/// What an organization states about a plugin it approved, whatever the type of the plugin.
/// </summary>
/// <remarks>
/// Assistant plugins and tool plugins each have a list of approvals of their own, because an approval
/// for one type must never count for the other. Both lists are read and combined alike, see
/// PluginApprovals, and enable plugins alike, see PluginActivations.
/// </remarks>
public interface IPluginApproval
{
    /// <summary>
    /// The hash of the approved plugin, in uppercase.
    /// </summary>
    public string PluginHash { get; set; }

    /// <summary>
    /// The name of the plugin, for whoever reads the configuration.
    /// </summary>
    public string DisplayName { get; set; }

    /// <summary>
    /// What the organization wants to say about the approval.
    /// </summary>
    public string Comment { get; set; }

    /// <summary>
    /// Who approved the plugin.
    /// </summary>
    public string ApprovedBy { get; set; }

    /// <summary>
    /// When the plugin was approved, or null when the organization states no time.
    /// </summary>
    public DateTimeOffset? ApprovedAtUtc { get; set; }

    /// <summary>
    /// Whether the organization wants the plugin to be enabled, instead of leaving that to the user.
    /// </summary>
    public bool Activate { get; set; }

    /// <summary>
    /// Whether the user may switch a plugin the organization enabled off again. It means nothing without Activate.
    /// </summary>
    public bool AllowUserOverride { get; set; }
}