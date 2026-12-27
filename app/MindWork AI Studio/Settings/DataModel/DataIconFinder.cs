using System.Linq.Expressions;

using AIStudio.Assistants.IconFinder;
using AIStudio.Provider;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores the settings of the Icon Finder assistant.
/// </summary>
/// <param name="configSelection">The managed-configuration selector.</param>
public sealed class DataIconFinder(Expression<Func<Data, DataIconFinder>>? configSelection = null) : IOptionalToolSelection
{
    /// <summary>
    /// Initializes an unmanaged settings instance of the Icon Finder assistant.
    /// </summary>
    public DataIconFinder() : this(null)
    {
    }

    /// <summary>
    /// Do we want to preselect any icon options?
    /// </summary>
    public bool PreselectOptions { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectOptions, false);
    
    /// <summary>
    /// The preselected icon source.
    /// </summary>
    public IconSources PreselectedSource { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedSource, IconSources.GENERIC);

    /// <summary>
    /// The minimum confidence level required for a provider to be considered.
    /// </summary>
    public ConfidenceLevel MinimumProviderConfidence { get; set; } = ManagedConfiguration.Register(configSelection, x => x.MinimumProviderConfidence, ConfidenceLevel.NONE);

    /// <summary>
    /// The preselected icon provider.
    /// </summary>
    public string PreselectedProvider { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedProvider, string.Empty);

    /// <inheritdoc/>
    public bool ShowToolSelection { get; set; } = ManagedConfiguration.Register(configSelection, x => x.ShowToolSelection, true);

    /// <inheritdoc/>
    public HashSet<string> PreselectedToolIds { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedToolIds, []);
}