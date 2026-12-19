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

    /// <summary>
    /// The Git repository which holds the whole folder data source has another branch checked out
    /// than the index holds, cf. DataSourceLocalDirectory.PinGitBranches.
    /// </summary>
    OTHER_GIT_BRANCH,

    /// <summary>
    /// Git is at work in the repository which holds the whole folder data source, e.g. while it
    /// checks out another branch, so its files may be half the one and half the other.
    /// </summary>
    GIT_AT_WORK,
}