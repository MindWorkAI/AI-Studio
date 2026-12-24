using AIStudio.Tools.PluginSystem.ToolPlugins;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Lists what users enter for a tool plugin, and which of these values its code can read.
/// </summary>
/// <remarks>
/// The titles are the words of the plugin: it may call a field "Password" without marking it as a
/// secret. Each field therefore says on its own whether the plugin can read it.
/// </remarks>
public partial class ToolPluginConnectionList : MSGComponentBase
{
    /// <summary>
    /// The connections of the plugin.
    /// </summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<ToolPluginConnection> Connections { get; set; } = [];
}