using AIStudio.Tools.PluginSystem.ToolPlugins;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Lists what a tool plugin may reach beyond Lua, as the capabilities of AI Studio describe it.
/// </summary>
/// <remarks>
/// The words of the plugin itself show up only as the reason its author gives, never as a fact.
/// </remarks>
public partial class ToolPluginPermissionList : MSGComponentBase
{
    /// <summary>
    /// The manifest of the plugin.
    /// </summary>
    [Parameter, EditorRequired]
    public ToolPluginManifest Manifest { get; set; } = ToolPluginManifest.NONE;

    [Inject]
    private ToolPluginCapabilities Capabilities { get; init; } = null!;
}