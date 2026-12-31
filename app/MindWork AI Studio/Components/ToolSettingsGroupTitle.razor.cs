using AIStudio.Tools.ToolCallingSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows the name of a group of tool settings, with the links which belong to it.
/// </summary>
public partial class ToolSettingsGroupTitle : ComponentBase
{
    /// <summary>
    /// The name of the group.
    /// </summary>
    [Parameter, EditorRequired]
    public string Label { get; set; } = string.Empty;

    [Parameter]
    public IReadOnlyList<ToolSettingsGroupLink> Links { get; set; } = [];
}