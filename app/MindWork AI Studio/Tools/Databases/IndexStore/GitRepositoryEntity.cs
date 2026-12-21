namespace AIStudio.Tools.Databases.IndexStore;

/// <summary>
/// The branch the index holds of one Git repository in a folder data source.
/// </summary>
/// <remarks>
/// A fact about the index, like the fingerprints of the files: runs write it, and repositories
/// come and go without anybody editing the data source. So the rows go with the data source row,
/// and a rebuild of the index binds every repository anew, to the branch checked out by then.
/// </remarks>
internal sealed class GitRepositoryEntity
{
    public string DataSourceId { get; set; } = string.Empty;

    /// <summary>
    /// The folder of the repository, relative to the folder of the data source, with / between
    /// folders; empty when the repository holds the whole data source.
    /// </summary>
    public string RepositoryPath { get; set; } = string.Empty;

    /// <summary>
    /// The branch whose files the index holds.
    /// </summary>
    public string IndexedBranch { get; set; } = string.Empty;

    /// <summary>
    /// When the user chose to index the branch checked out instead, until a run carried that out,
    /// or null otherwise.
    /// </summary>
    public DateTimeOffset? SwitchApprovedUtc { get; set; }
}