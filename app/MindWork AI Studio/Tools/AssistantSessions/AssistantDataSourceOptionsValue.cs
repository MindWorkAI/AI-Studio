using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.AssistantSessions;

/// <summary>
/// The data source options of an assistant, as a session snapshot holds them.
/// </summary>
/// <remarks>
/// The data source selection changes the options in place, so a snapshot keeps a copy of its own, and a copy gets a
/// new reference with every snapshot. Comparing by content tells a draft whose data sources changed from one whose
/// data sources stayed as they were.
/// </remarks>
public sealed record AssistantDataSourceOptionsValue : IAssistantSessionValue
{
    /// <summary>
    /// Keeps a copy of the given options.
    /// </summary>
    /// <param name="options">The options of the assistant.</param>
    public AssistantDataSourceOptionsValue(DataSourceOptions options) => this.Options = options.CreateCopy();

    /// <summary>
    /// The copy of the options; hand out a copy of it in turn, see CreateOptions.
    /// </summary>
    private DataSourceOptions Options { get; }

    /// <summary>
    /// Creates a copy of the options for the assistant, which it may change without changing the snapshot.
    /// </summary>
    public DataSourceOptions CreateOptions() => this.Options.CreateCopy();

    /// <inheritdoc />
    public bool HasSameValueAs(object other) => other is AssistantDataSourceOptionsValue otherValue
                                                && this.Options.DisableDataSources == otherValue.Options.DisableDataSources
                                                && this.Options.AutomaticDataSourceSelection == otherValue.Options.AutomaticDataSourceSelection
                                                && this.Options.AutomaticValidation == otherValue.Options.AutomaticValidation
                                                && this.Options.RetrievalMode == otherValue.Options.RetrievalMode
                                                && this.Options.PreselectedDataSourceIds.ToHashSet(StringComparer.Ordinal).SetEquals(otherValue.Options.PreselectedDataSourceIds);
}