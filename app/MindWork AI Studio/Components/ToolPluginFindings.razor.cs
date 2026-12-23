using AIStudio.Tools.PluginSystem.ToolPlugins;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows why a tool plugin is blocked, and what the prompt injection filter found in its texts.
/// </summary>
/// <remarks>
/// Shows nothing when there is nothing to object to.
/// </remarks>
public partial class ToolPluginFindings : MSGComponentBase
{
    /// <summary>
    /// What AI Studio decided about the plugin.
    /// </summary>
    [Parameter, EditorRequired]
    public ToolPluginTrust Trust { get; set; } = null!;

    /// <summary>
    /// The texts of the plugin after the filter went over them, or null while they are still being checked.
    /// </summary>
    [Parameter]
    public ToolPluginFilteredTexts? Texts { get; set; }
}