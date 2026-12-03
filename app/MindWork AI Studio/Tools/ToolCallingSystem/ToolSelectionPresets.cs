using System.Linq.Expressions;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What a configuration plugin presets for the tool selection of a component, if anything.
/// </summary>
/// <param name="Mode">How the plugin manages the value: locked, as an editable default, or not at all.</param>
/// <param name="Value">The preset value; meaningless while Mode is null.</param>
/// <typeparam name="T">The type of the value.</typeparam>
public readonly record struct ToolSelectionPreset<T>(ManagedConfigurationMode? Mode, T Value)
{
    /// <summary>
    /// Whether the organization fixed the value, so the user cannot change it.
    /// </summary>
    public bool IsLocked => this.Mode is ManagedConfigurationMode.LOCKED;

    /// <summary>
    /// Whether the organization only suggests the value, so the user's own choice comes first.
    /// </summary>
    public bool IsEditableDefault => this.Mode is ManagedConfigurationMode.EDITABLE_DEFAULT;
}

/// <summary>
/// Finds what a configuration plugin presets for the tool selection of each component.
/// </summary>
/// <remarks>
/// The presets live with the settings of each assistant, e.g., DataLegalCheck.ShowToolSelection,
/// so that an organization can lock the tools of one assistant and suggest those of another. The
/// user's own choices stay in DataTools. The sources count in this order: a locked preset, the
/// user's own choice, an editable preset, and the factory default of ToolSelectionFactoryDefaults;
/// SettingsManager.IsToolSelectionVisible and ToolRegistry.GetDefaultToolIds apply it.
/// </remarks>
public static class ToolSelectionPresets
{
    /// <summary>
    /// What a configuration plugin presets for whether a component shows its tool selection.
    /// </summary>
    /// <remarks>
    /// A component whose selection is always visible has no such preset.
    /// </remarks>
    public static ToolSelectionPreset<bool> GetVisibility(Components component) => component switch
    {
        Components.META_ASSISTANT => Visibility(x => x.AssistantBuilder, x => x.ShowToolSelection),
        Components.AGENDA_ASSISTANT => Visibility(x => x.Agenda, x => x.ShowToolSelection),
        Components.BIAS_DAY_ASSISTANT => Visibility(x => x.BiasOfTheDay, x => x.ShowToolSelection),
        Components.EMAIL_ASSISTANT => Visibility(x => x.EMail, x => x.ShowToolSelection),
        Components.GRAMMAR_SPELLING_ASSISTANT => Visibility(x => x.GrammarSpelling, x => x.ShowToolSelection),
        Components.I18N_ASSISTANT => Visibility(x => x.I18N, x => x.ShowToolSelection),
        Components.ICON_FINDER_ASSISTANT => Visibility(x => x.IconFinder, x => x.ShowToolSelection),
        Components.JOB_POSTING_ASSISTANT => Visibility(x => x.JobPostings, x => x.ShowToolSelection),
        Components.LEGAL_CHECK_ASSISTANT => Visibility(x => x.LegalCheck, x => x.ShowToolSelection),
        Components.MY_TASKS_ASSISTANT => Visibility(x => x.MyTasks, x => x.ShowToolSelection),
        Components.REWRITE_ASSISTANT => Visibility(x => x.RewriteImprove, x => x.ShowToolSelection),
        Components.SWOT_ANALYSIS_ASSISTANT => Visibility(x => x.SWOTAnalysis, x => x.ShowToolSelection),
        Components.SYNONYMS_ASSISTANT => Visibility(x => x.Synonyms, x => x.ShowToolSelection),
        Components.TEXT_SUMMARIZER_ASSISTANT => Visibility(x => x.TextSummarizer, x => x.ShowToolSelection),
        Components.TRANSLATION_ASSISTANT => Visibility(x => x.Translation, x => x.ShowToolSelection),

        _ => default,
    };

    /// <summary>
    /// What a configuration plugin presets for the tools preselected in a component.
    /// </summary>
    public static ToolSelectionPreset<IReadOnlySet<string>> GetToolIds(Components component) => component switch
    {
        Components.CHAT => ToolIds(x => x.Chat, x => x.PreselectedToolIds),
        Components.CODING_ASSISTANT => ToolIds(x => x.Coding, x => x.PreselectedToolIds),
        Components.SLIDE_BUILDER_ASSISTANT => ToolIds(x => x.SlideBuilder, x => x.PreselectedToolIds),
        Components.BATCH_PROCESSING_ASSISTANT => ToolIds(x => x.BatchProcessing, x => x.PreselectedToolIds),
        Components.META_ASSISTANT => ToolIds(x => x.AssistantBuilder, x => x.PreselectedToolIds),
        Components.AGENDA_ASSISTANT => ToolIds(x => x.Agenda, x => x.PreselectedToolIds),
        Components.BIAS_DAY_ASSISTANT => ToolIds(x => x.BiasOfTheDay, x => x.PreselectedToolIds),
        Components.EMAIL_ASSISTANT => ToolIds(x => x.EMail, x => x.PreselectedToolIds),
        Components.GRAMMAR_SPELLING_ASSISTANT => ToolIds(x => x.GrammarSpelling, x => x.PreselectedToolIds),
        Components.I18N_ASSISTANT => ToolIds(x => x.I18N, x => x.PreselectedToolIds),
        Components.ICON_FINDER_ASSISTANT => ToolIds(x => x.IconFinder, x => x.PreselectedToolIds),
        Components.JOB_POSTING_ASSISTANT => ToolIds(x => x.JobPostings, x => x.PreselectedToolIds),
        Components.LEGAL_CHECK_ASSISTANT => ToolIds(x => x.LegalCheck, x => x.PreselectedToolIds),
        Components.MY_TASKS_ASSISTANT => ToolIds(x => x.MyTasks, x => x.PreselectedToolIds),
        Components.REWRITE_ASSISTANT => ToolIds(x => x.RewriteImprove, x => x.PreselectedToolIds),
        Components.SWOT_ANALYSIS_ASSISTANT => ToolIds(x => x.SWOTAnalysis, x => x.PreselectedToolIds),
        Components.SYNONYMS_ASSISTANT => ToolIds(x => x.Synonyms, x => x.PreselectedToolIds),
        Components.TEXT_SUMMARIZER_ASSISTANT => ToolIds(x => x.TextSummarizer, x => x.PreselectedToolIds),
        Components.TRANSLATION_ASSISTANT => ToolIds(x => x.Translation, x => x.PreselectedToolIds),

        _ => NO_TOOL_IDS,
    };

    private static readonly ToolSelectionPreset<IReadOnlySet<string>> NO_TOOL_IDS = new(null, new HashSet<string>());

    private static ToolSelectionPreset<bool> Visibility<TClass>(Expression<Func<Data, TClass>> configSelection, Expression<Func<TClass, bool>> propertyExpression) =>
        ManagedConfiguration.TryGet(configSelection, propertyExpression, out var configMeta)
            ? new(configMeta.ManagedMode, configMeta.GetValue())
            : default;

    private static ToolSelectionPreset<IReadOnlySet<string>> ToolIds<TClass>(Expression<Func<Data, TClass>> configSelection, Expression<Func<TClass, ISet<string>>> propertyExpression) =>
        ManagedConfiguration.TryGet(configSelection, propertyExpression, out var configMeta)
            ? new(configMeta.ManagedMode, configMeta.GetValue().ToHashSet(StringComparer.Ordinal))
            : NO_TOOL_IDS;
}