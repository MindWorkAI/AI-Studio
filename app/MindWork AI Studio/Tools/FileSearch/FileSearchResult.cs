namespace AIStudio.Tools.FileSearch;

/// <summary>
/// One page of what a file search found.
/// </summary>
/// <param name="Hits">The files of the page, at most LocalFileSearch.HITS_PER_PAGE.</param>
/// <param name="Page">The page, starting at 1.</param>
/// <param name="HasMore">Whether the search found files beyond this page.</param>
/// <param name="InaccessibleFolderCount">How many folders the search could not read, e.g., for lack of permission.</param>
/// <param name="TimeBudgetExpired">Whether the search ran out of time, so that files may be missing.</param>
internal sealed record FileSearchResult(IReadOnlyList<FileSearchHit> Hits, int Page, bool HasMore, int InaccessibleFolderCount, bool TimeBudgetExpired);