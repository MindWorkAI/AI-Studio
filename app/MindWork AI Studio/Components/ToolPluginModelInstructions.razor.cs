using AIStudio.Tools.PluginSystem.ToolPlugins;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows everything a tool plugin tells the model, with the markers of the prompt injection filter.
/// </summary>
/// <remarks>
/// A part the filter changed is open from the start, so that nobody overlooks it.
/// </remarks>
public partial class ToolPluginModelInstructions : MSGComponentBase
{
    /// <summary>
    /// The texts of the plugin after the filter went over them.
    /// </summary>
    [Parameter, EditorRequired]
    public ToolPluginFilteredTexts Texts { get; set; } = null!;
}