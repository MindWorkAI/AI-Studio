namespace AIStudio.Tools.Services;

/// <summary>
/// A Git repository in a folder data source, and what the index does with it.
/// </summary>
/// <remarks>
/// When the data source keeps its repositories on their branch, a repository with another branch
/// checked out, or with Git at work in it, is kept: its files are out of reach, not gone, like those
/// of a folder which cannot be read. They stay in the index, and none of them counts as removed. Once
/// the branch the index holds is checked out again, the next run carries on as if nothing happened.
/// </remarks>
/// <param name="WorkTreePath">The full path of the folder of the repository.</param>
/// <param name="RepositoryPath">The folder of the repository relative to the folder of the data source, with / between folders, as the index stores it; empty when the repository holds the whole data source.</param>
/// <param name="IndexedBranch">The branch the index holds, or null when the index holds none, e.g. since the data source does not keep its repositories on a branch.</param>
/// <param name="CheckedOutBranch">The branch checked out, or null when HEAD names none, e.g. while it is detached.</param>
/// <param name="State">What the index does with the repository.</param>
public sealed record DataSourceGitRepository(string WorkTreePath, string RepositoryPath, string? IndexedBranch, string? CheckedOutBranch, DataSourceGitRepositoryState State);