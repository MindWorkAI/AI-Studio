using System.Linq.Expressions;

using AIStudio.Provider;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores the settings of the ERI Server assistant.
/// </summary>
/// <param name="configSelection">The managed-configuration selector.</param>
public sealed class DataERI(Expression<Func<Data, DataERI>>? configSelection = null)
{
    /// <summary>
    /// Initializes an unmanaged settings instance of the ERI Server assistant.
    /// </summary>
    public DataERI() : this(null)
    {
    }

    /// <summary>
    /// Should we automatically save any input made in the ERI assistant?
    /// </summary>
    /// <remarks>
    /// The assistant takes this as the state of its switch for saving the inputs. While a configuration plugin
    /// locks it, users cannot change the switch.
    /// </remarks>
    public bool AutoSaveChanges { get; set; } = ManagedConfiguration.Register(configSelection, x => x.AutoSaveChanges, true);

    /// <summary>
    /// Preselect any ERI options?
    /// </summary>
    public bool PreselectOptions { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectOptions, true);

    /// <summary>
    /// Data for the ERI servers.
    /// </summary>
    /// <remarks>
    /// Not managed: these are the servers the user describes in the assistant, which it saves while they work on
    /// them, not a preselection an organization could make for them.
    /// </remarks>
    public List<DataERIServer> ERIServers { get; set; } = new();

    /// <summary>
    /// The minimum confidence level required for a provider to be considered.
    /// </summary>
    public ConfidenceLevel MinimumProviderConfidence { get; set; } = ManagedConfiguration.Register(configSelection, x => x.MinimumProviderConfidence, ConfidenceLevel.NONE);

    /// <summary>
    /// Which coding provider should be preselected?
    /// </summary>
    /// <remarks>
    /// The assistant saves the provider used last here, together with the inputs, unless a configuration plugin
    /// locks it.
    /// </remarks>
    public string PreselectedProvider { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedProvider, string.Empty);

    /// <summary>
    /// Preselect a profile?
    /// </summary>
    public string PreselectedProfile { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedProfile, string.Empty);
}