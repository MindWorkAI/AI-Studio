namespace AIStudio.Tools.Databases.IndexStore;

/// <summary>
/// The branch the index holds of one Git repository in a folder data source.
/// </summary>
/// <param name="RepositoryPath">The folder of the repository, relative to the folder of the data source, with / between folders; empty when the repository holds the whole data source.</param>
/// <param name="IndexedBranch">The branch whose files the index holds.</param>
/// <param name="SwitchApprovedUtc">When the user chose to index the branch checked out instead, until a run carried that out, or null otherwise.</param>
public sealed record GitRepositoryRecord(string RepositoryPath, string IndexedBranch, DateTimeOffset? SwitchApprovedUtc);