namespace AIStudio.Settings.DataModel;

/// <summary>
/// The approval of an organization for one version of a tool plugin, named by its hash.
/// </summary>
/// <remarks>
/// The hash covers every file of the plugin, see ToolPluginHash, so a changed plugin needs a new
/// approval. The approval holds wherever the plugin lies: this is how a department hands out a plugin
/// without a configuration server.
/// </remarks>
public sealed class DataToolPluginApproval : IPluginApproval
{
    /// <inheritdoc />
    public string PluginHash { get; set; } = string.Empty;

    /// <inheritdoc />
    public string DisplayName { get; set; } = string.Empty;

    /// <inheritdoc />
    public string Comment { get; set; } = string.Empty;

    /// <inheritdoc />
    public string ApprovedBy { get; set; } = string.Empty;

    /// <inheritdoc />
    public DateTimeOffset? ApprovedAtUtc { get; set; }

    /// <inheritdoc />
    /// <remarks>
    /// Counts only for a copy the organization deployed with its configuration. It cannot update or
    /// withdraw a copy the user installed, so that one stays the decision of the user.
    /// </remarks>
    public bool Activate { get; set; }

    /// <inheritdoc />
    public bool AllowUserOverride { get; set; }
}