namespace AIStudio.Tools.Services;

/// <summary>
/// A Git repository in a folder data source whose files the index keeps as they are, since another
/// branch is checked out than the index holds, or since Git is at work in it.
/// </summary>
/// <remarks>
/// Its files are out of reach, not gone, like those of a folder which cannot be read: they stay in
/// the index, and none of them counts as removed. Once the branch the index holds is checked out
/// again, the next run carries on as if nothing happened.
/// </remarks>
/// <param name="WorkTreePath">The full path of the folder of the repository.</param>
/// <param name="RepositoryPath">The folder of the repository relative to the folder of the data source, with / between folders, as the index stores it; empty when the repository holds the whole data source.</param>
/// <param name="IndexedBranch">The branch the index holds, or null when the index holds none yet.</param>
/// <param name="CheckedOutBranch">The branch checked out, or null when HEAD names none, e.g. while it is detached.</param>
/// <param name="IsGitAtWork">Whether Git is at work in the repository. Its files are then out of reach until Git is done, whichever branch is checked out.</param>
public sealed record DataSourceHeldGitRepository(string WorkTreePath, string RepositoryPath, string? IndexedBranch, string? CheckedOutBranch, bool IsGitAtWork);