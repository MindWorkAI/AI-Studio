using System.Linq.Expressions;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.RAG;

/// <summary>
/// What a configuration plugin presets for one data source option of an assistant, if anything.
/// </summary>
/// <param name="Mode">How the plugin manages the value: locked, as an editable default, or not at all.</param>
/// <param name="Value">The preset value; meaningless while Mode is null.</param>
/// <typeparam name="T">The type of the value.</typeparam>
public readonly record struct AssistantDataSourcePreset<T>(ManagedConfigurationMode? Mode, T Value)
{
    /// <summary>
    /// Whether a configuration plugin manages the value at all.
    /// </summary>
    public bool IsManaged => this.Mode is not null;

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
/// What a configuration plugin presets for the data sources of one assistant.
/// </summary>
/// <param name="ShowSelection">Whether the assistant shows its data source selection.</param>
/// <param name="Disabled">Whether the data sources are switched off.</param>
/// <param name="AutomaticSelection">Whether an AI selects the data sources.</param>
/// <param name="AutomaticValidation">Whether an AI validates the retrieved data.</param>
/// <param name="RetrievalMode">How the data sources are searched.</param>
/// <param name="DataSourceIds">The IDs of the preselected data sources.</param>
public sealed record AssistantDataSourcePresetSet(
    AssistantDataSourcePreset<bool> ShowSelection,
    AssistantDataSourcePreset<bool> Disabled,
    AssistantDataSourcePreset<bool> AutomaticSelection,
    AssistantDataSourcePreset<bool> AutomaticValidation,
    AssistantDataSourcePreset<DataSourceRetrievalMode> RetrievalMode,
    AssistantDataSourcePreset<IReadOnlyList<string>> DataSourceIds)
{
    /// <summary>
    /// No preset at all, e.g., for a component without data sources.
    /// </summary>
    public static readonly AssistantDataSourcePresetSet NONE = new(default, default, default, default, default, new(null, []));

    /// <summary>
    /// Whether the organization locked every option the user could change, so the user has nothing left to choose.
    /// </summary>
    public bool LocksAllOptions => this.Disabled.IsLocked && this.AutomaticSelection.IsLocked && this.AutomaticValidation.IsLocked && this.RetrievalMode.IsLocked && this.DataSourceIds.IsLocked;

    /// <summary>
    /// Whether the organization locked at least one option.
    /// </summary>
    public bool LocksAnyOption => this.Disabled.IsLocked || this.AutomaticSelection.IsLocked || this.AutomaticValidation.IsLocked || this.RetrievalMode.IsLocked || this.DataSourceIds.IsLocked;
}

/// <summary>
/// Finds what a configuration plugin presets for the data sources of each assistant.
/// </summary>
/// <remarks>
/// The presets live with the settings of each assistant, see IAssistantDataSourceSettings, so that an organization can
/// lock the data sources of one assistant and suggest those of another. The user's own choices stay in
/// DataAssistantDataSources. The sources count in this order: a locked preset, the user's own choice, an editable
/// preset, and the factory default, see AssistantDataSourceFactoryDefaults.
/// </remarks>
public static class AssistantDataSourcePresets
{
    /// <summary>
    /// What a configuration plugin presets for the data sources of a component.
    /// </summary>
    public static AssistantDataSourcePresetSet Get(Components component) => component switch
    {
        Components.AGENDA_ASSISTANT => Read(x => x.Agenda),
        Components.META_ASSISTANT => Read(x => x.AssistantBuilder),
        Components.DYNAMIC_ASSISTANT => Read(x => x.AssistantPlugins),
        Components.BATCH_PROCESSING_ASSISTANT => Read(x => x.BatchProcessing),
        Components.BEYOND_FACTS_LAB_ASSISTANT => Read(x => x.BeyondFactsLab),
        Components.CODING_ASSISTANT => Read(x => x.Coding),
        Components.DOCUMENT_ANALYSIS_ASSISTANT => Read(x => x.DocumentAnalysis),
        Components.EMAIL_ASSISTANT => Read(x => x.EMail),
        Components.GRAMMAR_SPELLING_ASSISTANT => Read(x => x.GrammarSpelling),
        Components.ICON_FINDER_ASSISTANT => Read(x => x.IconFinder),
        Components.JOB_POSTING_ASSISTANT => Read(x => x.JobPostings),
        Components.LEGAL_CHECK_ASSISTANT => Read(x => x.LegalCheck),
        Components.MODEL_COMPARISON_ASSISTANT => Read(x => x.ModelComparison),
        Components.MY_TASKS_ASSISTANT => Read(x => x.MyTasks),
        Components.PROMPT_OPTIMIZER_ASSISTANT => Read(x => x.PromptOptimizer),
        Components.REWRITE_ASSISTANT => Read(x => x.RewriteImprove),
        Components.SLIDE_BUILDER_ASSISTANT => Read(x => x.SlideBuilder),
        Components.SWOT_ANALYSIS_ASSISTANT => Read(x => x.SWOTAnalysis),
        Components.SYNONYMS_ASSISTANT => Read(x => x.Synonyms),
        Components.TEXT_SUMMARIZER_ASSISTANT => Read(x => x.TextSummarizer),
        Components.TRANSLATION_ASSISTANT => Read(x => x.Translation),
        Components.VISUAL_BRIEFING_ASSISTANT => Read(x => x.VisualBriefing),

        _ => AssistantDataSourcePresetSet.NONE,
    };

    private static AssistantDataSourcePresetSet Read<TClass>(Expression<Func<Data, TClass>> configSelection) where TClass : IAssistantDataSourceSettings => new(
        Flag(configSelection, x => x.ShowDataSourceSelection),
        Flag(configSelection, x => x.PreselectedDataSourcesDisabled),
        Flag(configSelection, x => x.PreselectedDataSourcesAutomaticSelection),
        Flag(configSelection, x => x.PreselectedDataSourcesAutomaticValidation),
        ManagedConfiguration.TryGet(configSelection, x => x.PreselectedDataSourcesRetrievalMode, out var retrievalMode)
            ? new(retrievalMode.ManagedMode, retrievalMode.GetValue())
            : default,
        ManagedConfiguration.TryGet(configSelection, x => x.PreselectedDataSourceIds, out var dataSourceIds)
            ? new(dataSourceIds.ManagedMode, dataSourceIds.GetValue().ToList())
            : new(null, []));

    private static AssistantDataSourcePreset<bool> Flag<TClass>(Expression<Func<Data, TClass>> configSelection, Expression<Func<TClass, bool>> propertyExpression) =>
        ManagedConfiguration.TryGet(configSelection, propertyExpression, out var configMeta)
            ? new(configMeta.ManagedMode, configMeta.GetValue())
            : default;
}