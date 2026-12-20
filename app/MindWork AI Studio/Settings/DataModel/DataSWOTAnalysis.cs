using System.Linq.Expressions;

using AIStudio.Provider;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores the settings of the SWOT Analysis assistant.
/// </summary>
/// <param name="configSelection">The managed-configuration selector.</param>
public sealed class DataSWOTAnalysis(Expression<Func<Data, DataSWOTAnalysis>>? configSelection = null) : IOptionalToolSelection
{
    /// <summary>
    /// Initializes an unmanaged settings instance of the SWOT Analysis assistant.
    /// </summary>
    public DataSWOTAnalysis() : this(null)
    {
    }

    /// <summary>
    /// Preselect any SWOT analysis options?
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
    /// Preselect another target language?
    /// </summary>
    public string PreselectedOtherLanguage { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedOtherLanguage, string.Empty);

    /// <summary>
    /// Preselect any aspects that the SWOT analysis should focus on?
    /// </summary>
    public string PreselectedImportantAspects { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedImportantAspects, string.Empty);

    /// <summary>
    /// The minimum confidence level required for a provider to be considered.
    /// </summary>
    public ConfidenceLevel MinimumProviderConfidence { get; set; } = ManagedConfiguration.Register(configSelection, x => x.MinimumProviderConfidence, ConfidenceLevel.NONE);

    /// <summary>
    /// The preselected provider.
    /// </summary>
    public string PreselectedProvider { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedProvider, string.Empty);

    /// <inheritdoc/>
    public bool ShowToolSelection { get; set; } = ManagedConfiguration.Register(configSelection, x => x.ShowToolSelection, true);

    /// <inheritdoc/>
    public HashSet<string> PreselectedToolIds { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedToolIds, []);
}