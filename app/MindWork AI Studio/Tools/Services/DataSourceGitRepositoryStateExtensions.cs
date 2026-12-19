namespace AIStudio.Tools.Services;

public static class DataSourceGitRepositoryStateExtensions
{
    /// <param name="state">What the index does with the repository.</param>
    extension(DataSourceGitRepositoryState state)
    {
        /// <summary>
        /// Whether the index keeps the files of the repository as they are, since they are out of reach for now.
        /// </summary>
        /// <remarks>
        /// Their files are out of reach, not gone, like those of a folder which cannot be read: they
        /// stay in the index, and none of them counts as removed.
        /// </remarks>
        public bool IsKept => state is DataSourceGitRepositoryState.KEPT_OTHER_BRANCH or DataSourceGitRepositoryState.KEPT_GIT_AT_WORK;
    }
}