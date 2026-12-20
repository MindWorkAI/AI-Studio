namespace AIStudio.Tools.Services;

public enum DataSourceEmbeddingState
{
    IDLE,
    QUEUED,
    RUNNING,
    COMPLETED,
    FAILED,

    /// <summary>
    /// No run starts for the data source, and its index stays as it is, cf.
    /// DataSourceEmbeddingStatus.PauseReason.
    /// </summary>
    PAUSED,
}
