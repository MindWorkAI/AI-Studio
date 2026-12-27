namespace AIStudio.Tools.FileSearch;

/// <summary>
/// What a file search looks for, and where.
/// </summary>
/// <param name="Starts">Where the search begins, one folder per folder to search, in the order of the results.</param>
/// <param name="NamePatterns">The parsed file name patterns, with the wildcards * and ?. Selectors are not allowed, since they read files.</param>
/// <param name="Exclusions">The parsed list of excluded files and folders, cf. FileExclusions.</param>
/// <param name="ModifiedFromUtc">The earliest last change of a file, inclusive, in UTC; null for no limit.</param>
/// <param name="ModifiedUntilUtc">The time the last change of a file lies before, exclusive, in UTC; null for no limit.</param>
/// <param name="Order">The order of the files.</param>
/// <param name="Page">The page, from 1 to LocalFileSearch.MAX_PAGE.</param>
internal sealed record FileSearchRequest(IReadOnlyList<FileSearchStart> Starts, IReadOnlyList<string> NamePatterns, IReadOnlyList<string> Exclusions, DateTime? ModifiedFromUtc, DateTime? ModifiedUntilUtc, FileSearchOrder Order, int Page);