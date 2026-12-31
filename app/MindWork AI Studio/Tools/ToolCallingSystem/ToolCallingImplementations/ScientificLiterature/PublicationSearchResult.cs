namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// What a database found for a query.
/// </summary>
/// <param name="Publications">The publications of the page asked for, in the order of the database.</param>
/// <param name="TotalCount">How many publications match the query on all pages together.</param>
internal sealed record PublicationSearchResult(IReadOnlyList<Publication> Publications, int TotalCount);