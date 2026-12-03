using System.Linq.Expressions;

using AIStudio.Provider;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores the settings of the Bias of the Day assistant.
/// </summary>
/// <param name="configSelection">The managed-configuration selector.</param>
public sealed class DataBiasOfTheDay(Expression<Func<Data, DataBiasOfTheDay>>? configSelection = null)
{
    /// <summary>
    /// Initializes an unmanaged settings instance of the Bias of the Day assistant.
    /// </summary>
    public DataBiasOfTheDay() : this(null)
    {
    }

    /// <summary>
    /// A list of bias IDs that have been used.
    /// </summary>
    /// <remarks>
    /// Not managed: this records which biases the user already met, it preselects nothing. A value
    /// preset by an organization would hand every user the same history.
    /// </remarks>
    public List<int> UsedBias { get; set; } = new();

    /// <summary>
    /// When was the last bias drawn?
    /// </summary>
    /// <remarks>
    /// Not managed: this records when the user drew a bias, it preselects nothing.
    /// </remarks>
    public DateOnly DateLastBiasDrawn { get; set; } = DateOnly.MinValue;

    /// <summary>
    /// Which bias is the bias of the day? This isn't the bias id, but rather the chat id in the bias workspace.
    /// </summary>
    /// <remarks>
    /// Not managed: this points to a chat of the user, which exists only on their computer.
    /// </remarks>
    public Guid BiasOfTheDayChatId { get; set; } = Guid.Empty;

    /// <summary>
    /// Which bias is the bias of the day?
    /// </summary>
    /// <remarks>
    /// Not managed: this records the bias the user drew today, it preselects nothing.
    /// </remarks>
    public Guid BiasOfTheDayId { get; set; } = Guid.Empty;

    /// <summary>
    /// Restrict to one bias per day?
    /// </summary>
    public bool RestrictOneBiasPerDay { get; set; } = ManagedConfiguration.Register(configSelection, x => x.RestrictOneBiasPerDay, true);
    
    /// <summary>
    /// Preselect any rewrite options?
    /// </summary>
    public bool PreselectOptions { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectOptions, false);
    
    /// <summary>
    /// Preselect the language?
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
    /// Preselect a profile?
    /// </summary>
    public string PreselectedProfile { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedProfile, string.Empty);
    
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
}