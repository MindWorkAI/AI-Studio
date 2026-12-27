namespace AIStudio.Settings;

public static class IndexedDataSourceExtensions
{
    /// <param name="dataSource">A data source which AI Studio indexes itself.</param>
    extension(IIndexedDataSource dataSource)
    {
        /// <summary>
        /// Whether the user paused the updates of this data source, cf. UpdatesPausedSinceUtc.
        /// </summary>
        public bool AreUpdatesPaused => dataSource.UpdatesPausedSinceUtc is not null;
    }
}