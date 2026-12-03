using System.Linq.Expressions;

using AIStudio.Provider;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores the settings of the Translation assistant.
/// </summary>
/// <param name="configSelection">The managed-configuration selector.</param>
public sealed class DataTranslation(Expression<Func<Data, DataTranslation>>? configSelection = null) : IAssistantDataSourceSettings
{
    /// <summary>
    /// Initializes an unmanaged settings instance of the Translation assistant.
    /// </summary>
    public DataTranslation() : this(null)
    {
    }

    /// <summary>
    /// The live translation interval for debouncing in milliseconds.
    /// </summary>
    public int DebounceIntervalMilliseconds { get; set; } = ManagedConfiguration.Register(configSelection, x => x.DebounceIntervalMilliseconds, 1_500);

    /// <summary>
    /// Whether an interval for the live translation lies in the range the settings offer.
    /// </summary>
    public static bool IsValidDebounceIntervalMilliseconds(int value) => value is >= 500 and <= 3_000;

    /// <summary>
    /// Whether the translator asks on start to translate a document or a text, or starts with one of them right away.
    /// </summary>
    public AssistantStartMode StartMode { get; set; } = ManagedConfiguration.Register(configSelection, x => x.StartMode, AssistantStartMode.ASK_EVERY_TIME);

    /// <summary>
    /// Do we want to preselect any translator options?
    /// </summary>
    public bool PreselectOptions { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectOptions, false);

    /// <summary>
    /// Preselect the live translation?
    /// </summary>
    public bool PreselectLiveTranslation { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectLiveTranslation, false);

    /// <summary>
    /// Hide the web content reader?
    /// </summary>
    public bool HideWebContentReader { get; set; } = ManagedConfiguration.Register(configSelection, x => x.HideWebContentReader, false);

    /// <summary>
    /// Preselect the web content reader?
    /// </summary>
    public bool PreselectWebContentReader { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectWebContentReader, false);

    /// <summary>
    /// Preselect the text content cleaner?
    /// </summary>
    public bool PreselectContentCleaner { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectContentCleaner, false);

    /// <summary>
    /// Preselect the target language?
    /// </summary>
    public CommonLanguages PreselectedTargetLanguage { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedTargetLanguage, CommonLanguages.EN_US);

    /// <summary>
    /// Preselect any other language?
    /// </summary>
    public string PreselectOtherLanguage { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectOtherLanguage, string.Empty);
    
    /// <summary>
    /// The minimum confidence level required for a provider to be considered.
    /// </summary>
    public ConfidenceLevel MinimumProviderConfidence { get; set; } = ManagedConfiguration.Register(configSelection, x => x.MinimumProviderConfidence, ConfidenceLevel.NONE);
    
    /// <summary>
    /// The preselected translator provider.
    /// </summary>
    public string PreselectedProvider { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedProvider, string.Empty);

    /// <summary>
    /// Show the tool selection in this assistant, as a configuration plugin presets it?
    /// </summary>
    /// <remarks>
    /// Only a configuration plugin sets this, locked or as an editable default. The user's own
    /// choice lives in DataTools, and AI Studio's own default in ToolSelectionFactoryDefaults;
    /// SettingsManager.IsToolSelectionVisible weighs all of them.
    /// </remarks>
    public bool ShowToolSelection { get; set; } = ManagedConfiguration.Register(configSelection, x => x.ShowToolSelection, false);

    /// <summary>
    /// The tools or tool collections to preselect in this assistant, as a configuration plugin presets them.
    /// </summary>
    /// <remarks>
    /// Only a configuration plugin sets this, locked or as an editable default. The user's own
    /// choice lives in DataTools.DefaultToolIdsByComponent, and AI Studio's own default in
    /// ToolSelectionFactoryDefaults; ToolRegistry.GetDefaultToolIds weighs all of them.
    /// </remarks>
    public HashSet<string> PreselectedToolIds { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedToolIds, []);

    /// <inheritdoc />
    public bool ShowDataSourceSelection { get; set; } = ManagedConfiguration.Register(configSelection, x => x.ShowDataSourceSelection, true);

    /// <inheritdoc />
    public bool PreselectedDataSourcesDisabled { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedDataSourcesDisabled, true);

    /// <inheritdoc />
    public bool PreselectedDataSourcesAutomaticSelection { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedDataSourcesAutomaticSelection, false);

    /// <inheritdoc />
    public bool PreselectedDataSourcesAutomaticValidation { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedDataSourcesAutomaticValidation, false);

    /// <inheritdoc />
    public DataSourceRetrievalMode PreselectedDataSourcesRetrievalMode { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedDataSourcesRetrievalMode, DataSourceRetrievalMode.SEMANTIC_SEARCH);

    /// <inheritdoc />
    public List<string> PreselectedDataSourceIds { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedDataSourceIds, []);
}