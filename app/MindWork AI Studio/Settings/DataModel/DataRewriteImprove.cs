using System.Linq.Expressions;

using AIStudio.Assistants.RewriteImprove;
using AIStudio.Provider;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores the settings of the Rewrite & Improve assistant.
/// </summary>
/// <param name="configSelection">The managed-configuration selector.</param>
public sealed class DataRewriteImprove(Expression<Func<Data, DataRewriteImprove>>? configSelection = null) : IAssistantDataSourceSettings
{
    /// <summary>
    /// Initializes an unmanaged settings instance of the Rewrite & Improve assistant.
    /// </summary>
    public DataRewriteImprove() : this(null)
    {
    }

    /// <summary>
    /// Whether the rewrite & improve assistant asks on start to improve a document or a text, or starts with one of them right away.
    /// </summary>
    public AssistantStartMode StartMode { get; set; } = ManagedConfiguration.Register(configSelection, x => x.StartMode, AssistantStartMode.ASK_EVERY_TIME);

    /// <summary>
    /// Preselect any rewrite options?
    /// </summary>
    public bool PreselectOptions { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectOptions, false);
    
    /// <summary>
    /// Preselect the target language?
    /// </summary>
    public CommonLanguages PreselectedTargetLanguage { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedTargetLanguage, CommonLanguages.AS_IS);
    
    /// <summary>
    /// Preselect any other language?
    /// </summary>
    public string PreselectedOtherLanguage { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedOtherLanguage, string.Empty);

    /// <summary>
    /// Preselect any writing style?
    /// </summary>
    public WritingStyles PreselectedWritingStyle { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedWritingStyle, WritingStyles.NOT_SPECIFIED);

    /// <summary>
    /// Preselect any voice style?
    /// </summary>
    public SentenceStructure PreselectedSentenceStructure { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedSentenceStructure, SentenceStructure.NOT_SPECIFIED);
    
    /// <summary>
    /// The minimum confidence level required for a provider to be considered.
    /// </summary>
    public ConfidenceLevel MinimumProviderConfidence { get; set; } = ManagedConfiguration.Register(configSelection, x => x.MinimumProviderConfidence, ConfidenceLevel.NONE);
    
    /// <summary>
    /// Preselect a provider?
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