using System.Linq.Expressions;

using AIStudio.Provider;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores the settings of the Job Posting assistant.
/// </summary>
/// <param name="configSelection">The managed-configuration selector.</param>
public sealed class DataJobPostings(Expression<Func<Data, DataJobPostings>>? configSelection = null) : IAssistantDataSourceSettings
{
    /// <summary>
    /// Initializes an unmanaged settings instance of the Job Posting assistant.
    /// </summary>
    public DataJobPostings() : this(null)
    {
    }

    /// <summary>
    /// Do we want to preselect any translator options?
    /// </summary>
    public bool PreselectOptions { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectOptions, false);

    /// <summary>
    /// The mandatory information for the job posting.
    /// </summary>
    public string PreselectedMandatoryInformation { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedMandatoryInformation, string.Empty);

    /// <summary>
    /// The job description.
    /// </summary>
    public string PreselectedJobDescription { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedJobDescription, string.Empty);

    /// <summary>
    /// The qualifications required for the job.
    /// </summary>
    public string PreselectedQualifications { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedQualifications, string.Empty);

    /// <summary>
    /// What are the responsibilities of the job?
    /// </summary>
    public string PreselectedResponsibilities { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedResponsibilities, string.Empty);

    /// <summary>
    /// Which company name should be preselected?
    /// </summary>
    public string PreselectedCompanyName { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedCompanyName, string.Empty);

    /// <summary>
    /// Where should the work be done?
    /// </summary>
    public string PreselectedWorkLocation { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedWorkLocation, string.Empty);

    /// <summary>
    /// The preselected country legal framework.
    /// </summary>
    public string PreselectedCountryLegalFramework { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedCountryLegalFramework, string.Empty);
    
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