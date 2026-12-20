using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Where a component shows its tool selection, and which of its settings hold that selection.
/// </summary>
/// <remarks>
/// ComponentsExtensions.GetToolSelection maps each component to one of these. The settings are those of the data
/// the mapping got, so whatever writes to them writes to these settings. Each factory pairs a placement with the
/// settings it needs, so that a selection which the user may hide always comes with its switch.
/// </remarks>
public sealed class ToolSelectionSettings
{
    /// <summary>
    /// A component without a tool selection.
    /// </summary>
    public static readonly ToolSelectionSettings NONE = new(ToolSelectionPlacement.NONE, null, null);

    private ToolSelectionSettings(ToolSelectionPlacement placement, IToolPreselection? preselection, IOptionalToolSelection? visibility)
    {
        this.Placement = placement;
        this.Preselection = preselection;
        this.Visibility = visibility;
    }

    /// <summary>
    /// Where the component shows its tool selection.
    /// </summary>
    public ToolSelectionPlacement Placement { get; }

    /// <summary>
    /// The settings which hold the preselected tools; null for a component without a tool selection.
    /// </summary>
    public IToolPreselection? Preselection { get; }

    /// <summary>
    /// The settings which hold whether the tool selection shows; null unless the user may hide it.
    /// </summary>
    public IOptionalToolSelection? Visibility { get; }

    /// <summary>
    /// Whether the component shows its tool selection.
    /// </summary>
    public bool IsVisible => this.Placement is ToolSelectionPlacement.ALWAYS_VISIBLE || this.Visibility is { ShowToolSelection: true };

    /// <summary>
    /// The tool selection of a component which always shows it.
    /// </summary>
    /// <param name="settings">The settings which hold the preselected tools.</param>
    public static ToolSelectionSettings AlwaysVisible(IToolPreselection settings) => new(ToolSelectionPlacement.ALWAYS_VISIBLE, settings, null);

    /// <summary>
    /// The tool selection of a component which shows it as long as nobody hides it.
    /// </summary>
    /// <param name="settings">The settings which hold the preselected tools and whether the selection shows.</param>
    public static ToolSelectionSettings Optional(IOptionalToolSelection settings) => new(ToolSelectionPlacement.OPTIONAL, settings, settings);

    /// <summary>
    /// The tool selection of a component which chooses its tools in a field of its own.
    /// </summary>
    /// <param name="settings">The settings which hold the tools preselected in that field.</param>
    public static ToolSelectionSettings InOwnField(IToolPreselection settings) => new(ToolSelectionPlacement.OWN_FIELD, settings, null);
}