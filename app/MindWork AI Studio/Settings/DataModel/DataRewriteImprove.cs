using System.Linq.Expressions;

using AIStudio.Assistants.RewriteImprove;
using AIStudio.Provider;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores the settings of the Rewrite & Improve assistant.
/// </summary>
/// <param name="configSelection">The managed-configuration selector.</param>
public sealed class DataRewriteImprove(Expression<Func<Data, DataRewriteImprove>>? configSelection = null) : IOptionalToolSelection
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

    /// <inheritdoc/>
    public bool ShowToolSelection { get; set; } = ManagedConfiguration.Register(configSelection, x => x.ShowToolSelection, false);

    /// <inheritdoc/>
    public HashSet<string> PreselectedToolIds { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedToolIds, []);
}