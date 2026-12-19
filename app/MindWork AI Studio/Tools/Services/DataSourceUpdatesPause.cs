namespace AIStudio.Tools.Services;

/// <summary>
/// Why the updates of a data source are paused.
/// </summary>
public enum DataSourceUpdatesPause
{
    NONE,

    /// <summary>
    /// The user paused them, cf. IIndexedDataSource.UpdatesPausedSinceUtc.
    /// </summary>
    BY_USER,
}