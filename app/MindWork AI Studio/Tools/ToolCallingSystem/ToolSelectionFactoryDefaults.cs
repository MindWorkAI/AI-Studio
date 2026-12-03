using System.Collections.Frozen;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// How the tool selection of a component looks as long as nobody chose otherwise.
/// </summary>
/// <param name="IsVisible">Whether the selection is visible.</param>
/// <param name="IsAlwaysVisible">Whether the selection is visible for good, so the user has no switch to hide it.</param>
/// <param name="ToolIds">The tools or collections which are selected.</param>
public sealed record ToolSelectionFactoryDefault(bool IsVisible, bool IsAlwaysVisible, IReadOnlySet<string> ToolIds);

/// <summary>
/// The tool selection of each component as AI Studio ships it.
/// </summary>
/// <remarks>
/// The last of the sources which decide about a tool selection: an organization's locked value
/// comes first, then the user's own choice, then an organization's editable default, and only then
/// this. A user's own choice is stored apart from this table, so a change here in a later version
/// never overrides it.<br/><br/>
/// A tool named here only counts while it could run at all: one which the organization or the
/// user switched off, or whose preview is off, is left out, see ToolRegistry.GetDefaultToolIds.
/// Whether the provider is trusted enough is decided when a message is sent, as for every other
/// selection.
/// </remarks>
public static class ToolSelectionFactoryDefaults
{
    private static readonly ToolSelectionFactoryDefault HIDDEN = new(false, false, FrozenSet<string>.Empty);

    private static readonly ToolSelectionFactoryDefault ALWAYS_VISIBLE = new(true, true, FrozenSet<string>.Empty);

    private static readonly ToolSelectionFactoryDefault VISIBLE = new(true, false, FrozenSet<string>.Empty);

    /// <remarks>
    /// The selection is visible where tools may help with the task, so users learn that they can
    /// pick some; it stays hidden in assistants which only work on a given text, where tools add
    /// time and cost without a gain. No tool is preselected: the user decides, here or in the
    /// settings of each assistant. The batch processing and the document analysis are missing on
    /// purpose, since they show their tools in fields of their own.
    /// </remarks>
    private static readonly FrozenDictionary<Components, ToolSelectionFactoryDefault> DEFAULTS = new Dictionary<Components, ToolSelectionFactoryDefault>
    {
        [Components.CHAT] = ALWAYS_VISIBLE,
        [Components.CODING_ASSISTANT] = ALWAYS_VISIBLE,
        [Components.SLIDE_BUILDER_ASSISTANT] = ALWAYS_VISIBLE,

        [Components.META_ASSISTANT] = VISIBLE,
        [Components.SYNONYMS_ASSISTANT] = VISIBLE,
        [Components.EMAIL_ASSISTANT] = VISIBLE,
        [Components.SWOT_ANALYSIS_ASSISTANT] = VISIBLE,
        [Components.MY_TASKS_ASSISTANT] = VISIBLE,
        [Components.AGENDA_ASSISTANT] = VISIBLE,
        [Components.JOB_POSTING_ASSISTANT] = VISIBLE,
        [Components.LEGAL_CHECK_ASSISTANT] = VISIBLE,
        [Components.ICON_FINDER_ASSISTANT] = VISIBLE,
    }.ToFrozenDictionary();

    /// <summary>
    /// Looks up the factory default of a component.
    /// </summary>
    /// <remarks>
    /// Tests replace this for their duration and restore it afterward, so that they can check the
    /// rules with an entry the shipped table does not hold. The app itself never replaces it.
    /// </remarks>
    internal static Func<Components, ToolSelectionFactoryDefault> Lookup { get; set; } = component => DEFAULTS.GetValueOrDefault(component, HIDDEN);

    /// <summary>
    /// The factory default of a component; hidden and without tools for a component the table does not name.
    /// </summary>
    public static ToolSelectionFactoryDefault Get(Components component) => Lookup(component);
}