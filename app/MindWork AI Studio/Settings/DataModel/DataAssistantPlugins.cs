using System.Linq.Expressions;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores the settings which all assistant plugins share.
/// </summary>
/// <remarks>
/// Every assistant plugin runs as Components.DYNAMIC_ASSISTANT, so its data sources are preset for all of them at once.
/// </remarks>
/// <param name="configSelection">The managed-configuration selector.</param>
public sealed class DataAssistantPlugins(Expression<Func<Data, DataAssistantPlugins>>? configSelection = null) : IAssistantDataSourceSettings
{
    /// <summary>
    /// Initializes unmanaged settings of the assistant plugins.
    /// </summary>
    public DataAssistantPlugins() : this(null)
    {
    }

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