using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// A menu with the spacing of a dense menu and the text of a normal one, for the compact rows of the
/// chat page.
/// </summary>
/// <remarks>
/// A dense MudMenu sets the text of its items a size smaller, but leaves their icons at the usual 24
/// pixels, so the text looks too small next to them. This menu keeps the dense spacing, gives the text
/// the size it has in every other menu of the app, and draws the icons at 20 pixels, see the rules for
/// <see cref="LIST_CLASS"/> in app.css. The rules live there rather than in styles of this component: a
/// menu opens in a popover, outside of every component.<br/><br/>
/// The menu opens when the pointer rests on its button, and closes again once the pointer left the
/// button and the menu, both after MudBlazor's delay of 300 milliseconds. A click opens it as well, and
/// it stays open until the next click, wherever that goes. MudBlazor's own button would close a menu
/// which the pointer opened already, as the click toggles it, so the menu brings a button of its own,
/// which only opens it. The second click closes it all the same: the overlay of an open menu lies
/// above its button, see ModalOverlay in Program.cs. Touch and pen open the menu by tapping only.
/// </remarks>
public partial class CompactMenu : ComponentBase
{
    /// <summary>
    /// Whether the menu is open, for screen readers.
    /// </summary>
    private bool isOpen;

    private MudMenu? menu;

    /// <summary>
    /// The class of the menu's list, whose text and icons app.css sizes.
    /// </summary>
    private const string LIST_CLASS = "compact-menu-list";

    /// <summary>
    /// The class of the menu's popover, which app.css outlines.
    /// </summary>
    /// <remarks>
    /// A compact menu opens over rows which look just like its own entries, and MudBlazor's shadow
    /// falls mostly below a popover, so the menu would hardly stand out at its upper edge.
    /// </remarks>
    private const string POPOVER_CLASS = "compact-menu-popover";

    /// <summary>
    /// The icon of the button which opens the menu.
    /// </summary>
    [Parameter]
    public string? Icon { get; set; }

    /// <summary>
    /// The size of the button which opens the menu.
    /// </summary>
    [Parameter]
    public Size Size { get; set; } = Size.Medium;

    /// <summary>
    /// Classes of the button which opens the menu, such as a color other than that of the text.
    /// </summary>
    [Parameter]
    public string? ButtonClass { get; set; }

    /// <summary>
    /// What a screen reader announces for the button which opens the menu.
    /// </summary>
    [Parameter]
    public string? AriaLabel { get; set; }

    /// <summary>
    /// The point of the button the menu opens at.
    /// </summary>
    /// <remarks>
    /// By default, the menu opens below its button and to the right of it, as text runs: the list of the
    /// chat page stands at the left of the window, so there is room on the right, and the menu covers
    /// little of the list and nothing of the row it acts on.
    /// </remarks>
    [Parameter]
    public Origin? AnchorOrigin { get; set; } = Origin.BottomLeft;

    /// <summary>
    /// The point of the menu which meets the anchor.
    /// </summary>
    [Parameter]
    public Origin TransformOrigin { get; set; } = Origin.TopLeft;

    /// <summary>
    /// Called with true when the menu opens and with false when it closes.
    /// </summary>
    [Parameter]
    public EventCallback<bool> OpenChanged { get; set; }

    /// <summary>
    /// The items of the menu.
    /// </summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>
    /// Every other parameter of MudMenu, handed on as it is, such as MaxHeight.
    /// </summary>
    /// <remarks>
    /// These reach MudMenu without their type, so give each one as an expression with @, as in
    /// MaxHeight="@MenuDefaults.MAX_HEIGHT": a plain value such as Disabled="true" arrives as text, which
    /// MudMenu cannot take. A parameter needing a type of its own, as an enumeration or a callback does,
    /// gets a parameter of this component instead.
    /// </remarks>
    [Parameter(CaptureUnmatchedValues = true)]
    public Dictionary<string, object>? AdditionalAttributes { get; set; }

    /// <summary>
    /// Closes the menu.
    /// </summary>
    /// <remarks>
    /// Every <see cref="CompactMenuItem"/> calls this before it does what it does, see the remarks there.
    /// </remarks>
    public Task CloseAsync() => this.menu?.CloseMenuAsync() ?? Task.CompletedTask;

    private async Task MenuOpenChanged(bool isOpenNow)
    {
        this.isOpen = isOpenNow;
        await this.OpenChanged.InvokeAsync(isOpenNow);
    }
}