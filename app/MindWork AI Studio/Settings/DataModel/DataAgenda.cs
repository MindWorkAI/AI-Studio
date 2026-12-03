using System.Linq.Expressions;

using AIStudio.Assistants.Agenda;
using AIStudio.Provider;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores the settings of the Agenda assistant.
/// </summary>
/// <param name="configSelection">The managed-configuration selector.</param>
public sealed class DataAgenda(Expression<Func<Data, DataAgenda>>? configSelection = null) : IAssistantDataSourceSettings
{
    /// <summary>
    /// Initializes an unmanaged settings instance of the Agenda assistant.
    /// </summary>
    public DataAgenda() : this(null)
    {
    }

    /// <summary>
    /// Preselect any agenda options?
    /// </summary>
    public bool PreselectOptions { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectOptions, false);

    public string PreselectName { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectName, string.Empty);

    public string PreselectTopic { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectTopic, string.Empty);

    public string PreselectObjective { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectObjective, string.Empty);

    public string PreselectModerator { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectModerator, string.Empty);

    public string PreselectDuration { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectDuration, string.Empty);

    public string PreselectStartTime { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectStartTime, string.Empty);

    public bool PreselectIntroduceParticipants { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectIntroduceParticipants, false);

    public NumberParticipants PreselectNumberParticipants { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectNumberParticipants, NumberParticipants.NOT_SPECIFIED);

    public bool PreselectActiveParticipation { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectActiveParticipation, false);

    public bool PreselectIsMeetingVirtual { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectIsMeetingVirtual, true);

    public string PreselectLocation { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectLocation, string.Empty);

    public bool PreselectJointDinner { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectJointDinner, false);

    public bool PreselectSocialActivity { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectSocialActivity, false);

    public bool PreselectArriveAndDepart { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectArriveAndDepart, false);

    public int PreselectLunchTime { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectLunchTime, 0);

    public int PreselectBreakTime { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectBreakTime, 0);

    /// <summary>
    /// Whether a lunch time in minutes fits the settings, whose slider goes up to 120.
    /// </summary>
    public static bool IsValidLunchTime(int value) => value is >= 0 and <= 120;

    /// <summary>
    /// Whether a break time in minutes fits the settings, whose slider goes up to 60.
    /// </summary>
    public static bool IsValidBreakTime(int value) => value is >= 0 and <= 60;
    
    /// <summary>
    /// Preselect the target language?
    /// </summary>
    public CommonLanguages PreselectedTargetLanguage { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedTargetLanguage, CommonLanguages.AS_IS);
    
    /// <summary>
    /// Preselect any other language?
    /// </summary>
    public string PreselectedOtherLanguage { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedOtherLanguage, string.Empty);
    
    /// <summary>
    /// The minimum confidence level required for a provider to be considered.
    /// </summary>
    public ConfidenceLevel MinimumProviderConfidence { get; set; } = ManagedConfiguration.Register(configSelection, x => x.MinimumProviderConfidence, ConfidenceLevel.NONE);
    
    /// <summary>
    /// Preselect a agenda provider?
    /// </summary>
    public string PreselectedProvider { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedProvider, string.Empty);

    /// <summary>
    /// Preselect a profile?
    /// </summary>
    public string PreselectedProfile { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedProfile, string.Empty);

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