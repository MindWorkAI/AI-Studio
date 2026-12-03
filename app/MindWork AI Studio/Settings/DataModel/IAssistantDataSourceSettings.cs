namespace AIStudio.Settings.DataModel;

/// <summary>
/// The data source settings which a configuration plugin may preset for an assistant.
/// </summary>
/// <remarks>
/// Each assistant which offers data sources implements this in its data class, so that an organization can lock the
/// data sources of one assistant and suggest those of another, e.g., <c>DataLegalCheck.PreselectedDataSourceIds</c>.
/// Only configuration plugins set these values; the user's own choice is kept apart, in DataAssistantDataSources, so
/// that removing the plugin hands it back unchanged. The values name the same options as those of the chat, see
/// DataChat. AssistantDataSourcePresets reads them, and PluginConfiguration processes them for every data class.
/// </remarks>
public interface IAssistantDataSourceSettings
{
    /// <summary>
    /// Whether the assistant shows its data source selection at all.
    /// </summary>
    /// <remarks>
    /// Only counts while a configuration plugin manages it, then with or without AllowUserOverride: the user
    /// switches the data sources on and off, but hiding the selection is a decision of the organization.
    /// </remarks>
    public bool ShowDataSourceSelection { get; set; }

    /// <summary>
    /// Whether the data sources are switched off.
    /// </summary>
    public bool PreselectedDataSourcesDisabled { get; set; }

    /// <summary>
    /// Whether an AI selects the data sources.
    /// </summary>
    public bool PreselectedDataSourcesAutomaticSelection { get; set; }

    /// <summary>
    /// Whether an AI validates the retrieved data.
    /// </summary>
    public bool PreselectedDataSourcesAutomaticValidation { get; set; }

    /// <summary>
    /// How the data sources are searched.
    /// </summary>
    public DataSourceRetrievalMode PreselectedDataSourcesRetrievalMode { get; set; }

    /// <summary>
    /// The IDs of the preselected data sources.
    /// </summary>
    public List<string> PreselectedDataSourceIds { get; set; }
}