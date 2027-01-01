namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// A database of scientific literature which finds publications.
/// </summary>
internal interface IPublicationSearch : IScholarlyBackend
{
    /// <summary>
    /// Searches the database.
    /// </summary>
    /// <remarks>
    /// The implementation translates the query into the language of its database, and keeps to the limits of the operator,
    /// see ServiceRequestGate. It returns the texts as the database sent them, since the tool filters them all at once. The
    /// ID and the address of a publication pass no filter, nor do its ID at arXiv and its version, so the implementation
    /// builds them itself, from an ID it checked.
    /// </remarks>
    /// <param name="query">What to search for.</param>
    /// <param name="reportProgress">Tells the user what the search waits for.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The publications of the page asked for.</returns>
    /// <exception cref="ScholarlyDatabaseException">The database did not answer.</exception>
    public Task<PublicationSearchResult> SearchAsync(PublicationQuery query, Action<ToolProgress> reportProgress, CancellationToken token);
}