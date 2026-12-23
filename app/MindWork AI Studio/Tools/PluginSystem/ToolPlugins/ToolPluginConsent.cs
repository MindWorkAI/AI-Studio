namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// The consent of the user to one version of a tool plugin, kept in the settings.
/// </summary>
/// <remarks>
/// The hash alone decides whether the consent holds. The rest describes the version the user agreed
/// to, so that AI Studio can show what is different once the plugin changed, see ToolPluginChange: its
/// permissions, its connections, its collections, its tools, and its files. Except for the
/// permissions, only their hashes are kept.
/// </remarks>
public sealed class ToolPluginConsent
{
    /// <summary>
    /// The ID of the plugin.
    /// </summary>
    public Guid PluginId { get; set; }

    /// <summary>
    /// The hash over all files of the plugin, see ToolPluginHash.
    /// </summary>
    public string PluginHash { get; set; } = string.Empty;

    /// <summary>
    /// The namespace of the plugin.
    /// </summary>
    public string Namespace { get; set; } = string.Empty;

    /// <summary>
    /// The permissions of the plugin, see ToolPluginManifest.PermissionsJson.
    /// </summary>
    public string PermissionsJson { get; set; } = string.Empty;

    /// <summary>
    /// The hash of each file, by its path relative to the plugin directory.
    /// </summary>
    public Dictionary<string, string> FileHashes { get; set; } = [];

    /// <summary>
    /// The hash of each connection, by its key, see ToolPluginPartHashes.
    /// </summary>
    public Dictionary<string, string> ConnectionHashes { get; set; } = [];

    /// <summary>
    /// The hash of each collection, by its key, see ToolPluginPartHashes.
    /// </summary>
    public Dictionary<string, string> CollectionHashes { get; set; } = [];

    /// <summary>
    /// The hash of each tool, by its key, see ToolPluginPartHashes.
    /// </summary>
    public Dictionary<string, string> ToolHashes { get; set; } = [];

    /// <summary>
    /// When the user consented.
    /// </summary>
    public DateTimeOffset ConsentedAtUtc { get; set; }

    /// <summary>
    /// Records the consent to a plugin as it is now.
    /// </summary>
    /// <param name="plugin">The plugin the user consents to.</param>
    /// <param name="consentedAt">When the user consented.</param>
    public static ToolPluginConsent To(PluginTools plugin, DateTimeOffset consentedAt) => new()
    {
        PluginId = plugin.Id,
        PluginHash = plugin.Snapshot.Hash,
        Namespace = plugin.Manifest.Namespace,
        PermissionsJson = plugin.Manifest.PermissionsJson,
        FileHashes = new Dictionary<string, string>(plugin.Snapshot.FileHashes, StringComparer.Ordinal),
        ConnectionHashes = plugin.Manifest.Connections.ToDictionary(connection => connection.Key, ToolPluginPartHashes.Of, StringComparer.Ordinal),
        CollectionHashes = plugin.Manifest.Collections.ToDictionary(collection => collection.Key, ToolPluginPartHashes.Of, StringComparer.Ordinal),
        ToolHashes = plugin.Manifest.Tools.ToDictionary(tool => tool.Key, ToolPluginPartHashes.Of, StringComparer.Ordinal),
        ConsentedAtUtc = consentedAt.ToUniversalTime(),
    };

    /// <summary>
    /// Whether the user consented to exactly this version of the plugin.
    /// </summary>
    /// <remarks>
    /// The namespace is part of the hashed files already. It is compared all the same, since the
    /// settings and the secrets of a plugin are kept under it.
    /// </remarks>
    /// <param name="plugin">The plugin as it is now.</param>
    public bool Covers(PluginTools plugin) => this.PluginId == plugin.Id
        && !string.IsNullOrWhiteSpace(this.PluginHash)
        && string.Equals(this.PluginHash, plugin.Snapshot.Hash, StringComparison.Ordinal)
        && string.Equals(this.Namespace, plugin.Manifest.Namespace, StringComparison.Ordinal);
}