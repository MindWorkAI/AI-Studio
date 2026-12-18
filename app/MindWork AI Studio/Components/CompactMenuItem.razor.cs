using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// An entry of a <see cref="CompactMenu"/>.
/// </summary>
/// <remarks>
/// MudBlazor closes a menu only once the click of its entry was handled. Many entries remove their own
/// menu while they are handled, e.g., by deleting the row it belongs to or by closing the panel it sits
/// in. Each compact menu opens on the pointer, which leaves MudBlazor's menu with a cancellation token,
/// and a removed menu keeps that token disposed: closing it afterwards throws and ends the connection to
/// the app. This entry therefore closes its menu first, see CompactMenu.CloseAsync, and only then calls
/// OnClick. A confirmation which an entry asks for then no longer opens behind the menu, either. The
/// entries of a menu nested in a compact menu, such as the formats of an export, are of this kind as
/// well, but the compact menu does not reach them: MudBlazor shows the content of every menu apart from
/// where the menu sits, see MudPopoverProvider, and only the menu itself hands itself down to its
/// entries. Such an entry closes all menus through its own one instead, up to the compact menu.
/// </remarks>
public partial class CompactMenuItem : ComponentBase
{
    [CascadingParameter]
    private CompactMenu? Menu { get; set; }

    /// <summary>
    /// The MudBlazor menu this entry sits in, also when it is nested in a compact menu.
    /// </summary>
    [CascadingParameter]
    private MudMenu? ParentMenu { get; set; }

    /// <summary>
    /// Whether this entry closes its menu itself, before it acts, so that MudBlazor must not close it afterward.
    /// </summary>
    private bool ClosesMenu => this.Menu is not null || this.ParentMenu is not null;

    [Parameter]
    public string? Icon { get; set; }

    [Parameter]
    public Color IconColor { get; set; } = Color.Inherit;

    /// <summary>
    /// The text of the entry, unless it has content of its own.
    /// </summary>
    [Parameter]
    public string? Label { get; set; }

    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    [Parameter]
    public bool Disabled { get; set; }

    [Parameter]
    public string? Class { get; set; }

    /// <summary>
    /// What the entry does, called once its menu is closed.
    /// </summary>
    [Parameter]
    public EventCallback OnClick { get; set; }

    private async Task ClickAsync()
    {
        if (this.Menu is not null)
            await this.Menu.CloseAsync();
        else if (this.ParentMenu is not null)
            await this.ParentMenu.CloseAllMenusAsync();

        await this.OnClick.InvokeAsync();
    }
}