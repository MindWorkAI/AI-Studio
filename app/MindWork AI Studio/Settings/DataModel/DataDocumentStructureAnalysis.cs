using System.Linq.Expressions;

using AIStudio.Provider;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// The settings of the AI task which finds out what the places and parts of a document template mean.
/// </summary>
/// <remarks>
/// The task runs once per template file, before an export fills the template for the first time. Like the
/// summary of a chat, it has no switch for its preselection: without a provider of its own, it runs with a
/// fallback which the caller chooses, e.g., the provider which wrote the content to export.
/// </remarks>
public sealed class DataDocumentStructureAnalysis(Expression<Func<Data, DataDocumentStructureAnalysis>>? configSelection = null)
{
    /// <summary>
    /// The default constructor for the JSON deserializer.
    /// </summary>
    public DataDocumentStructureAnalysis() : this(null)
    {
    }

    /// <summary>
    /// The provider which analyzes templates; empty for a fallback.
    /// </summary>
    public string PreselectedProvider { get; set; } = ManagedConfiguration.Register(configSelection, n => n.PreselectedProvider, string.Empty);

    /// <summary>
    /// The minimum confidence level of every provider which analyzes a template, the fallbacks included.
    /// </summary>
    /// <remarks>
    /// Templates of organizations may be confidential themselves, unlike the answer of a chat, which the provider
    /// that wrote it saw anyway.
    /// </remarks>
    public ConfidenceLevel MinimumProviderConfidence { get; set; } = ManagedConfiguration.Register(configSelection, n => n.MinimumProviderConfidence, ConfidenceLevel.NONE);
}