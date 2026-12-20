using System.Linq.Expressions;

using AIStudio.Provider;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores the settings of the Bias of the Day assistant.
/// </summary>
/// <param name="configSelection">The managed-configuration selector.</param>
public sealed class DataBiasOfTheDay(Expression<Func<Data, DataBiasOfTheDay>>? configSelection = null) : IOptionalToolSelection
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

    /// <inheritdoc/>
    public bool ShowToolSelection { get; set; } = ManagedConfiguration.Register(configSelection, x => x.ShowToolSelection, false);

    /// <inheritdoc/>
    public HashSet<string> PreselectedToolIds { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedToolIds, []);
}