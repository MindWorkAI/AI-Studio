namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// A database of scientific literature which hands out the full texts of its papers.
/// </summary>
/// <remarks>
/// PaperLibrary asks it only for what the cache does not hold, so an implementation keeps no files itself. It keeps to the
/// limits of the operator, see ServiceRequestGate, with one gate for everything it sends there.
/// </remarks>
internal interface IPaperProvider : IScholarlyBackend
{
    /// <summary>
    /// Reads which paper of this database a text names.
    /// </summary>
    /// <param name="text">An ID with the prefix of the database, see Publication.Id, or the web address of a paper.</param>
    /// <returns>The paper, whether or not the database has it, or null when the text names none of this database.</returns>
    public PaperReference? FindReference(string text);

    /// <summary>
    /// Returns the address of the document of a paper, such as its PDF file.
    /// </summary>
    /// <remarks>
    /// FindReference reads it as a wish for the document, see PaperReference.WantsDocument. So it also names a paper to the
    /// tool whose pages somebody goes on reading.
    /// </remarks>
    /// <param name="id">The ID of the paper, see Publication.Id.</param>
    public string GetDocumentAddress(string id);

    /// <summary>
    /// Asks what the database says about a paper.
    /// </summary>
    /// <remarks>
    /// The ID of the publication always names a version, where the database keeps several ones, so that a model reads all parts
    /// of a paper from the same text. As with a search, the ID and the address pass no filter, see IPublicationSearch.
    /// </remarks>
    /// <param name="reference">The paper, see FindReference.</param>
    /// <param name="reportProgress">Tells the user what the request waits for.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The publication, or null when the database does not have it.</returns>
    /// <exception cref="ScholarlyDatabaseException">The database did not answer.</exception>
    public Task<Publication?> FindPublicationAsync(PaperReference reference, Action<ToolProgress> reportProgress, CancellationToken token);

    /// <summary>
    /// Loads the full text of a paper into a file.
    /// </summary>
    /// <remarks>
    /// Whichever form is wanted, the other one is better than none: the file tells which one it is.
    /// </remarks>
    /// <param name="publication">The paper, see FindPublicationAsync.</param>
    /// <param name="wantsDocument">Whether the document itself is wanted, see PaperReference.WantsDocument. Never true while the settings allow no documents.</param>
    /// <param name="documents">Whether documents such as PDF files may be loaded, and how large they may be.</param>
    /// <param name="reportProgress">Tells the user what the request waits for.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The file, or why there is none.</returns>
    /// <exception cref="ScholarlyDatabaseException">The database did not answer.</exception>
    public Task<PaperFullText> LoadFullTextAsync(Publication publication, bool wantsDocument, WebDocumentSettings documents, Action<ToolProgress> reportProgress, CancellationToken token);
}