using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// A list in a frame of its own, below a small label.
/// </summary>
/// <remarks>
/// Where the page around it is a column of a fixed height, such as the page of the data sources in
/// the panel of tools and data sources, the list may fill the room the page leaves and scroll on its
/// own, so the choices above it stay in view. Elsewhere, it is as tall as its rows.
/// </remarks>
public partial class FramedList : ComponentBase
{
    /// <summary>
    /// What the list holds, in a word or two.
    /// </summary>
    [Parameter]
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// Whether the list fills the room its page leaves and scrolls on its own.
    /// </summary>
    /// <remarks>
    /// Only in a page which is a flex column of a fixed height. Several such lists share the room, and
    /// each keeps the height of about two rows.
    /// </remarks>
    [Parameter]
    public bool FillsHeight { get; set; }

    /// <summary>
    /// Additional class names, separated by space, such as a margin.
    /// </summary>
    [Parameter]
    public string Class { get; set; } = string.Empty;

    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    private string Classes
    {
        get
        {
            var classes = "framed-list";
            if (this.FillsHeight)
                classes += " fills-height";

            if (!string.IsNullOrWhiteSpace(this.Class))
                classes += $" {this.Class}";

            return classes;
        }
    }
}