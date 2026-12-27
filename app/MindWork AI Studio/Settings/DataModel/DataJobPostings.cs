using System.Linq.Expressions;

using AIStudio.Provider;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores the settings of the Job Posting assistant.
/// </summary>
/// <param name="configSelection">The managed-configuration selector.</param>
public sealed class DataJobPostings(Expression<Func<Data, DataJobPostings>>? configSelection = null) : IOptionalToolSelection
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

    /// <inheritdoc/>
    public bool ShowToolSelection { get; set; } = ManagedConfiguration.Register(configSelection, x => x.ShowToolSelection, true);

    /// <inheritdoc/>
    public HashSet<string> PreselectedToolIds { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedToolIds, []);
}