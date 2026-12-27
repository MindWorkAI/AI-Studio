// The property ToolApprovalMode shares its name with its type, so its default names the type through this alias:
using ApprovalMode = AIStudio.Settings.DataModel.ToolApprovalMode;

namespace AIStudio.Settings.DataModel.PreviousModels;

/// <summary>
/// The settings of the tools, as settings files up to version V7 store them.
/// </summary>
/// <remarks>
/// Version V8 moved the tool selection of each component into the settings of that component, see
/// SettingsMigrations.MigrateV7ToV8. DataTools describes the other settings.
/// </remarks>
public sealed class DataToolsV7
{
    /// <summary>
    /// The settings the user entered per tool: tool ID, then field name.
    /// </summary>
    public Dictionary<string, Dictionary<string, string>> Settings { get; set; } = [];

    /// <summary>
    /// The tool collections preselected per component, keyed by the name of the component in Components.
    /// </summary>
    public Dictionary<string, HashSet<string>> DefaultToolIdsByComponent { get; set; } = [];

    /// <summary>
    /// The components which showed their tool selection, by their names in Components.
    /// </summary>
    /// <remarks>
    /// The chat, the Coding assistant, and the Slide Assistant always showed it; every other component hid it
    /// unless the user switched it on, which put the component here.
    /// </remarks>
    public HashSet<string> VisibleToolSelectionComponents { get; set; } = [];

    /// <summary>
    /// Whether the tools are switched on at all.
    /// </summary>
    public bool EnableTools { get; set; } = true;

    /// <summary>
    /// Which tool calls the user confirms before they run.
    /// </summary>
    public ToolApprovalMode ToolApprovalMode { get; set; } = ApprovalMode.ASK_FOR_TOOLS_REQUIRING_APPROVAL;

    /// <summary>
    /// Which tool collections require confirmation, as the organization decided.
    /// </summary>
    public Dictionary<string, string> ToolApprovalByToolId { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Which tool collections require confirmation, as the user chose.
    /// </summary>
    public Dictionary<string, string> UserToolApprovalByToolId { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Whether the user may allow a tool which needs confirmation for a whole chat.
    /// </summary>
    public bool AllowApprovingToolsForWholeChat { get; set; } = true;

    /// <summary>
    /// The tool collections an organization switched off.
    /// </summary>
    public HashSet<string> DisabledToolIds { get; set; } = [];

    /// <summary>
    /// The tool collections the user switched off.
    /// </summary>
    public HashSet<string> UserDisabledToolIds { get; set; } = [];

    /// <summary>
    /// The minimum provider confidence per tool collection.
    /// </summary>
    public Dictionary<string, string> MinimumProviderConfidenceByToolId { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Tool settings an organization fixed, keyed by "toolId.fieldName".
    /// </summary>
    public Dictionary<string, string> LockedToolSettings { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Tool settings an organization pre-filled but left changeable, keyed by "toolId.fieldName".
    /// </summary>
    public Dictionary<string, string> DefaultToolSettings { get; set; } = new(StringComparer.Ordinal);
}