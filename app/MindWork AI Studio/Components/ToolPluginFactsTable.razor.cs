using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.PluginSystem.ToolPlugins;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows where a tool plugin comes from, who vouches for it, and which version of it this is.
/// </summary>
public partial class ToolPluginFactsTable : MSGComponentBase
{
    /// <summary>
    /// The plugin.
    /// </summary>
    [Parameter, EditorRequired]
    public PluginTools Plugin { get; set; } = null!;

    /// <summary>
    /// What AI Studio decided about this version of the plugin.
    /// </summary>
    [Parameter, EditorRequired]
    public ToolPluginTrust Trust { get; set; } = null!;

    private string AuthorsText => this.Plugin.Authors.Length > 0 ? string.Join(", ", this.Plugin.Authors) : this.T("No authors specified");

    /// <summary>
    /// The beginning and the end of the hash, enough to compare it with another one at a glance.
    /// </summary>
    private string ShortHash => this.Trust.PluginHash is { Length: > 16 } hash ? $"{hash[..8]}...{hash[^8..]}" : this.Trust.PluginHash;

    private static string FormatTime(DateTimeOffset time) => time.ToLocalTime().ToString("g", I18N.I.Culture);
}