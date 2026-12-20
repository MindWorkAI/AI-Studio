using System.Linq.Expressions;

using AIStudio.Assistants.TextSummarizer;
using AIStudio.Provider;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores the settings of the Text Summarizer assistant.
/// </summary>
/// <param name="configSelection">The managed-configuration selector.</param>
public sealed class DataTextSummarizer(Expression<Func<Data, DataTextSummarizer>>? configSelection = null) : IOptionalToolSelection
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

    /// <inheritdoc/>
    public bool ShowToolSelection { get; set; } = ManagedConfiguration.Register(configSelection, x => x.ShowToolSelection, false);

    /// <inheritdoc/>
    public HashSet<string> PreselectedToolIds { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedToolIds, []);
}