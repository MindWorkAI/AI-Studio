using AIStudio.Settings;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Layout;

/// <summary>
/// One link of the navigation, with the warning badge for an item which needs the attention of the user.
/// </summary>
/// <remarks>
/// The navigation shows its items in three ways, depending on NavBehavior: with their names, with tooltips, or
/// with their icons alone. A tooltip stays outside of the link, with the layout which decides on it.
/// </remarks>
public partial class NavBarLink : ComponentBase
{
    [Inject]
    private SettingsManager SettingsManager { get; init; } = null!;

    /// <summary>
    /// The item the link leads to.
    /// </summary>
    [Parameter, EditorRequired]
    public NavBarItem Item { get; set; } = null!;

    /// <summary>
    /// Whether the link shows the name of the item next to its icon.
    /// </summary>
    [Parameter]
    public bool ShowName { get; set; }
}