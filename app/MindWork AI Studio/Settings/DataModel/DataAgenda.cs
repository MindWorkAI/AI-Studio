using System.Linq.Expressions;

using AIStudio.Assistants.Agenda;
using AIStudio.Provider;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores the settings of the Agenda assistant.
/// </summary>
/// <param name="configSelection">The managed-configuration selector.</param>
public sealed class DataAgenda(Expression<Func<Data, DataAgenda>>? configSelection = null)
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
    public bool PreselectOptions { get; set; }

    public string PreselectName { get; set; } = string.Empty;

    public string PreselectTopic { get; set; } = string.Empty;

    public string PreselectObjective { get; set; } = string.Empty;

    public string PreselectModerator { get; set; } = string.Empty;

    public string PreselectDuration { get; set; } = string.Empty;

    public string PreselectStartTime { get; set; } = string.Empty;

    public bool PreselectIntroduceParticipants { get; set; }

    public NumberParticipants PreselectNumberParticipants { get; set; } = NumberParticipants.NOT_SPECIFIED;

    public bool PreselectActiveParticipation { get; set; }

    public bool PreselectIsMeetingVirtual { get; set; } = true;

    public string PreselectLocation { get; set; } = string.Empty;

    public bool PreselectJointDinner { get; set; }

    public bool PreselectSocialActivity { get; set; }

    public bool PreselectArriveAndDepart { get; set; }

    public int PreselectLunchTime { get; set; }

    public int PreselectBreakTime { get; set; }
    
    /// <summary>
    /// Preselect the target language?
    /// </summary>
    public CommonLanguages PreselectedTargetLanguage { get; set; }
    
    /// <summary>
    /// Preselect any other language?
    /// </summary>
    public string PreselectedOtherLanguage { get; set; } = string.Empty;
    
    /// <summary>
    /// The minimum confidence level required for a provider to be considered.
    /// </summary>
    public ConfidenceLevel MinimumProviderConfidence { get; set; } = ConfidenceLevel.NONE;
    
    /// <summary>
    /// Preselect a agenda provider?
    /// </summary>
    public string PreselectedProvider { get; set; } = string.Empty;

    /// <summary>
    /// Preselect a profile?
    /// </summary>
    public string PreselectedProfile { get; set; } = string.Empty;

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