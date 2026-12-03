namespace AIStudio.Settings.DataModel;

/// <summary>
/// The data source options the user chose for one assistant, option by option.
/// </summary>
/// <remarks>
/// An option the user never changed stays null, so that it keeps following the organization's editable default or the
/// factory default, e.g., the data sources preselected for new chats. An option the organization locked is never
/// recorded here, so that the user's own earlier choice comes back once the organization lets the option go. See
/// AssistantDataSourceDefaults.RecordChoice and AssistantDataSourceDefaults.Resolve.
/// </remarks>
public sealed class AssistantDataSourceChoice
{
    /// <summary>
    /// Whether the data sources are switched off, or null when the user did not choose.
    /// </summary>
    public bool? DisableDataSources { get; set; }

    /// <summary>
    /// Whether an AI selects the data sources, or null when the user did not choose.
    /// </summary>
    public bool? AutomaticDataSourceSelection { get; set; }

    /// <summary>
    /// Whether an AI validates the retrieved data, or null when the user did not choose.
    /// </summary>
    public bool? AutomaticValidation { get; set; }

    /// <summary>
    /// How the data sources are searched, or null when the user did not choose.
    /// </summary>
    /// <remarks>
    /// Wrapped in a class, since the settings cannot read a nullable enum, see AssistantDataSourceRetrievalModeChoice.
    /// </remarks>
    public AssistantDataSourceRetrievalModeChoice? RetrievalMode { get; set; }

    /// <summary>
    /// The IDs of the preselected data sources, or null when the user did not choose. An empty list means that the
    /// user chose to preselect none.
    /// </summary>
    public List<string>? PreselectedDataSourceIds { get; set; }
}