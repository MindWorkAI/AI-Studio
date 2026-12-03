using System.Collections.Frozen;

namespace AIStudio.Tools.RAG;

/// <summary>
/// Whether an assistant offers data sources, and whether they are switched on as AI Studio ships it.
/// </summary>
public enum AssistantDataSourceFactoryDefault
{
    /// <summary>
    /// The assistant offers no data sources at all, e.g., because its requests are built in a way passages would break.
    /// </summary>
    NOT_SUPPORTED,

    /// <summary>
    /// The assistant offers data sources, but they are switched off until somebody switches them on.
    /// </summary>
    OFF,

    /// <summary>
    /// The assistant offers data sources and has them switched on.
    /// </summary>
    /// <remarks>
    /// Switched on alone searches nothing yet: somebody still has to select data sources or let an AI select them,
    /// see DataSourceOptions.IsEnabled.
    /// </remarks>
    ON,
}

/// <summary>
/// Which assistants offer data sources, and with which default, as AI Studio ships it.
/// </summary>
/// <remarks>
/// The last of the sources which decide about the data sources of an assistant: an organization's locked value comes
/// first, then the user's own choice, then an organization's editable default, and only then this. The chat is
/// missing on purpose; it has data source defaults of its own, see DataChat.<br/><br/>
/// An assistant which is not supported never offers data sources, whatever a configuration plugin or the user set:
/// its requests are built in a way which passages would break, or it works on nothing passages could help with.
/// </remarks>
public static class AssistantDataSourceFactoryDefaults
{
    /// <remarks>
    /// Switched on where the task often rests on documents of the user or of their organization; offered but switched
    /// off where the assistant mostly works on the text the user gives it. The Visual Briefing assistant is missing on
    /// purpose: its stages answer with JSON in a fixed shape, and it builds its chats without the data source options.
    /// </remarks>
    private static readonly FrozenDictionary<Components, AssistantDataSourceFactoryDefault> DEFAULTS = new Dictionary<Components, AssistantDataSourceFactoryDefault>
    {
        [Components.DOCUMENT_ANALYSIS_ASSISTANT] = AssistantDataSourceFactoryDefault.ON,
        [Components.LEGAL_CHECK_ASSISTANT] = AssistantDataSourceFactoryDefault.ON,
        [Components.TEXT_SUMMARIZER_ASSISTANT] = AssistantDataSourceFactoryDefault.ON,
        [Components.EMAIL_ASSISTANT] = AssistantDataSourceFactoryDefault.ON,
        [Components.AGENDA_ASSISTANT] = AssistantDataSourceFactoryDefault.ON,
        [Components.SWOT_ANALYSIS_ASSISTANT] = AssistantDataSourceFactoryDefault.ON,
        [Components.MY_TASKS_ASSISTANT] = AssistantDataSourceFactoryDefault.ON,
        [Components.SLIDE_BUILDER_ASSISTANT] = AssistantDataSourceFactoryDefault.ON,
        [Components.PROMPT_OPTIMIZER_ASSISTANT] = AssistantDataSourceFactoryDefault.ON,
        [Components.DYNAMIC_ASSISTANT] = AssistantDataSourceFactoryDefault.ON,
        [Components.BATCH_PROCESSING_ASSISTANT] = AssistantDataSourceFactoryDefault.ON,
        [Components.BEYOND_FACTS_LAB_ASSISTANT] = AssistantDataSourceFactoryDefault.ON,
        [Components.META_ASSISTANT] = AssistantDataSourceFactoryDefault.ON,
        [Components.MODEL_COMPARISON_ASSISTANT] = AssistantDataSourceFactoryDefault.ON,

        [Components.JOB_POSTING_ASSISTANT] = AssistantDataSourceFactoryDefault.OFF,
        [Components.CODING_ASSISTANT] = AssistantDataSourceFactoryDefault.OFF,
        [Components.TRANSLATION_ASSISTANT] = AssistantDataSourceFactoryDefault.OFF,
        [Components.GRAMMAR_SPELLING_ASSISTANT] = AssistantDataSourceFactoryDefault.OFF,
        [Components.REWRITE_ASSISTANT] = AssistantDataSourceFactoryDefault.OFF,
        [Components.SYNONYMS_ASSISTANT] = AssistantDataSourceFactoryDefault.OFF,
        [Components.ICON_FINDER_ASSISTANT] = AssistantDataSourceFactoryDefault.OFF,
    }.ToFrozenDictionary();

    /// <summary>
    /// The assistants which offer data sources at all.
    /// </summary>
    public static IReadOnlyList<Components> SupportedComponents { get; } = DEFAULTS
        .Where(entry => entry.Value is not AssistantDataSourceFactoryDefault.NOT_SUPPORTED)
        .Select(entry => entry.Key)
        .Order()
        .ToList();

    /// <summary>
    /// The factory default of a component; not supported for a component the table does not name.
    /// </summary>
    public static AssistantDataSourceFactoryDefault Get(Components component) => DEFAULTS.GetValueOrDefault(component, AssistantDataSourceFactoryDefault.NOT_SUPPORTED);

    /// <summary>
    /// Whether a component offers data sources at all.
    /// </summary>
    public static bool IsSupported(Components component) => Get(component) is not AssistantDataSourceFactoryDefault.NOT_SUPPORTED;
}