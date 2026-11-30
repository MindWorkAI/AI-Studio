using System.Linq.Expressions;

using AIStudio.Assistants.TextSummarizer;
using AIStudio.Provider;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores the settings of the Text Summarizer assistant.
/// </summary>
/// <param name="configSelection">The managed-configuration selector.</param>
public sealed class DataTextSummarizer(Expression<Func<Data, DataTextSummarizer>>? configSelection = null)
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
    public bool PreselectOptions { get; set; }

    
    /// <summary>
    /// Hide the web content reader?
    /// </summary>
    public bool HideWebContentReader { get; set; }

    /// <summary>
    /// Preselect the web content reader?
    /// </summary>
    public bool PreselectWebContentReader { get; set; }

    /// <summary>
    /// Preselect the text content cleaner?
    /// </summary>
    public bool PreselectContentCleaner { get; set; }
    
    /// <summary>
    /// Preselect the target language?
    /// </summary>
    public CommonLanguages PreselectedTargetLanguage { get; set; }

    /// <summary>
    /// Preselect any other language?
    /// </summary>
    public string PreselectedOtherLanguage { get; set; } = string.Empty;

    /// <summary>
    /// Preselect the complexity?
    /// </summary>
    public Complexity PreselectedComplexity { get; set; }
    
    /// <summary>
    /// Preselect any expertise in a field?
    /// </summary>
    public string PreselectedExpertInField { get; set; } = string.Empty;
    
    /// <summary>
    /// Preselect any important aspects that the summarizer should take into account?
    /// </summary>
    public string PreselectedImportantAspects { get; set; } = string.Empty;
    
    /// <summary>
    /// The minimum confidence level required for a provider to be considered.
    /// </summary>
    public ConfidenceLevel MinimumProviderConfidence { get; set; } = ConfidenceLevel.NONE;
    
    /// <summary>
    /// Preselect a text summarizer provider?
    /// </summary>
    public string PreselectedProvider { get; set; } = string.Empty;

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
}