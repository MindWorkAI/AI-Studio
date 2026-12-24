using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows one text of a tool plugin exactly as the model reads it, with every space and line break.
/// </summary>
public partial class ToolPluginModelText : ComponentBase
{
    /// <summary>
    /// What the text is.
    /// </summary>
    [Parameter, EditorRequired]
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// The text.
    /// </summary>
    [Parameter, EditorRequired]
    public string Text { get; set; } = string.Empty;
}