using System.Linq.Expressions;

using AIStudio.Assistants.TextSummarizer;
using AIStudio.Provider;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores the settings of the Text Summarizer assistant.
/// </summary>
/// <param name="configSelection">The managed-configuration selector.</param>
public sealed class DataTextSummarizer(Expression<Func<Data, DataTextSummarizer>>? configSelection = null) : IAssistantDataSourceSettings
{
    /// <summary>
    /// Initializes an unmanaged settings instance of the Text Summarizer assistant.
    /// </summary>
    public DataTextSummarizer() : this(null)
    {
    }

    /// <summary>
    /// Preselect any text summarizer options?
    /// </summary>
    public bool PreselectOptions { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectOptions, false);

    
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
    public CommonLanguages PreselectedTargetLanguage { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedTargetLanguage, CommonLanguages.AS_IS);

    /// <summary>
    /// Preselect any other language?
    /// </summary>
    public string PreselectedOtherLanguage { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedOtherLanguage, string.Empty);

    /// <summary>
    /// Preselect the complexity?
    /// </summary>
    public Complexity PreselectedComplexity { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedComplexity, Complexity.NO_CHANGE);
    
    /// <summary>
    /// Preselect any expertise in a field?
    /// </summary>
    public string PreselectedExpertInField { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedExpertInField, string.Empty);
    
    /// <summary>
    /// Preselect any important aspects that the summarizer should take into account?
    /// </summary>
    public string PreselectedImportantAspects { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedImportantAspects, string.Empty);
    
    /// <summary>
    /// The minimum confidence level required for a provider to be considered.
    /// </summary>
    public ConfidenceLevel MinimumProviderConfidence { get; set; } = ManagedConfiguration.Register(configSelection, x => x.MinimumProviderConfidence, ConfidenceLevel.NONE);
    
    /// <summary>
    /// Preselect a text summarizer provider?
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