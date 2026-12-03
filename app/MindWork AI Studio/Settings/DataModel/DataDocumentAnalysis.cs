using System.Linq.Expressions;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores the settings of the Document Analysis assistant.
/// </summary>
/// <param name="configSelection">The managed-configuration selector.</param>
public sealed class DataDocumentAnalysis(Expression<Func<Data, DataDocumentAnalysis>>? configSelection = null) : IAssistantDataSourceSettings
{
    /// <summary>
    /// Initializes unmanaged settings of the Document Analysis assistant.
    /// </summary>
    public DataDocumentAnalysis() : this(null)
    {
    }

    /// <summary>
    /// Configured document analysis policies.
    /// </summary>
    public List<DataDocumentAnalysisPolicy> Policies { get; set; } = [];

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