namespace AIStudio.Settings.DataModel;

/// <summary>
/// How the user chose to search the data sources of one assistant.
/// </summary>
/// <remarks>
/// A class of its own instead of a nullable enum: the settings read every enum through TolerantEnumConverter, which
/// cannot read a nullable one. See AssistantDataSourceChoice.RetrievalMode.
/// </remarks>
public sealed class AssistantDataSourceRetrievalModeChoice
{
    /// <summary>
    /// The chosen retrieval mode.
    /// </summary>
    public DataSourceRetrievalMode Mode { get; set; } = DataSourceRetrievalMode.SEMANTIC_SEARCH;
}