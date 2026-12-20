using System.Linq.Expressions;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores the settings of the Localization assistant.
/// </summary>
/// <param name="configSelection">The managed-configuration selector.</param>
public class DataI18N(Expression<Func<Data, DataI18N>>? configSelection = null) : IOptionalToolSelection
{
    /// <summary>
    /// Initializes an unmanaged settings instance of the Localization assistant.
    /// </summary>
    public DataI18N() : this(null)
    {
    }

    /// <summary>
    /// Preselect any I18N options?
    /// </summary>
    public bool PreselectOptions { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectOptions, false);
    
    /// <summary>
    /// Preselect a language plugin to where the new content should compare to?
    /// </summary>
    public Guid PreselectedLanguagePluginId { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedLanguagePluginId, Guid.Empty);

    /// <summary>
    /// Preselect the target language?
    /// </summary>
    public CommonLanguages PreselectedTargetLanguage { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedTargetLanguage, CommonLanguages.EN_GB);

    /// <summary>
    /// Preselect any other language?
    /// </summary>
    public string PreselectOtherLanguage { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectOtherLanguage, string.Empty);
    
    /// <summary>
    /// Which LLM provider should be preselected?
    /// </summary>
    public string PreselectedProvider { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedProvider, string.Empty);

    /// <inheritdoc/>
    public bool ShowToolSelection { get; set; } = ManagedConfiguration.Register(configSelection, x => x.ShowToolSelection, false);

    /// <inheritdoc/>
    public HashSet<string> PreselectedToolIds { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedToolIds, []);
}