using AIStudio.Tools.RAG;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// Gets a paper for the tools: out of the cache, or else from its database.
/// </summary>
/// <remarks>
/// Every request counts against the limits of the database, so nothing is asked twice: a paper in the cache takes no request
/// at all once its version is known, and several chats which want the same paper at once share the load. Only somebody who
/// wants the document of a paper which was read as a web page before, or the other way around, loads it once more.
/// </remarks>
/// <param name="cache">Keeps the papers.</param>
/// <param name="logger">The logger.</param>
internal sealed class PaperLibrary(ScholarlyDocumentCache cache, ILogger<PaperLibrary> logger)
{
    /// <summary>
    /// The extension of a text which AI Studio converted, such as from the HTML version of a paper.
    /// </summary>
    public const string MARKDOWN_EXTENSION = ".md";

    /// <summary>
    /// The extension of a PDF file, as a database hands it out.
    /// </summary>
    public const string PDF_EXTENSION = ".pdf";

    private readonly SharedRequests<string, LoadedPaper> loads = new();

    /// <summary>
    /// Gets a paper.
    /// </summary>
    /// <param name="reference">The paper.</param>
    /// <param name="documents">Whether documents such as PDF files may be read, and how large they may be.</param>
    /// <param name="reportProgress">Tells the user what the call waits for.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The paper, or null when its database does not have it.</returns>
    /// <exception cref="ScholarlyDatabaseException">The database did not answer.</exception>
    public async Task<LoadedPaper?> LoadAsync(PaperReference reference, WebDocumentSettings documents, Action<ToolProgress> reportProgress, CancellationToken token)
    {
        // Where the settings allow no documents, the other form is all there is:
        var wantsDocument = reference.WantsDocument && documents.Access is not DocumentAccess.OFF;
        if (reference.NamesVersion && await this.TryReadKeptAsync(reference.Provider, reference.Id, wantsDocument, documents, token) is { } keptPaper)
            return keptPaper;

        if (await reference.Provider.FindPublicationAsync(reference, reportProgress, token) is not { } publication)
            return null;

        return await this.loads.RunAsync(wantsDocument ? reference.Provider.GetDocumentAddress(publication.Id) : publication.Id, async loadToken =>
        {
            // Without a version in the reference, or when another chat was faster, the cache may still have it:
            if (await this.TryReadKeptAsync(reference.Provider, publication.Id, wantsDocument, documents, loadToken) is { } paper)
                return paper;

            var fullText = await reference.Provider.LoadFullTextAsync(publication, wantsDocument, documents, reportProgress, loadToken);
            if (fullText.FilePath is not { } filePath)
            {
                logger.LogInformation("A paper has no full text to read. Database={Database}, Reason={Reason}", reference.Provider.Name, fullText.MissingBecause);
                return new(publication, null, null, fullText.MissingBecause);
            }

            try
            {
                // A document which nobody asked for tells that there is no other form:
                var isDocument = !IsMarkdown(fullText.FileExtension);
                var addedPaper = await cache.AddAsync(reference.Provider.SettingsGroup, publication, fullText.License, filePath, fullText.FileExtension, isDocument && !wantsDocument, loadToken);
                logger.LogInformation("A paper was loaded from its database. Database={Database}, IsDocument={IsDocument}", reference.Provider.Name, isDocument);
                return Describe(addedPaper, isDocument ? addedPaper.DocumentPath : addedPaper.WebVersionPath, documents);
            }
            finally
            {
                // Gone already, unless the cache could not take it:
                File.Delete(filePath);
            }
        }, token);
    }

    /// <summary>
    /// Reads a paper out of the cache, or returns null when the wanted form is not there.
    /// </summary>
    private async Task<LoadedPaper?> TryReadKeptAsync(IPaperProvider provider, string id, bool wantsDocument, WebDocumentSettings documents, CancellationToken token)
    {
        if (await cache.TryFindAsync(provider.SettingsGroup, id, token) is not { } paper || paper.FindFile(wantsDocument) is not { } filePath)
            return null;

        cache.MarkAsUsed(filePath);
        logger.LogInformation("A paper was there already, so its database is not asked for it. Database={Database}, IsDocument={IsDocument}", provider.Name, !IsMarkdown(filePath));
        return Describe(paper, filePath, documents);
    }

    /// <summary>
    /// Describes a paper of the cache, whose file may be a document loaded before the settings ruled documents out.
    /// </summary>
    private static LoadedPaper Describe(CachedPaper paper, string? filePath, WebDocumentSettings documents) => documents.Access is DocumentAccess.OFF && filePath is not null && !IsMarkdown(filePath)
        ? new(paper.Publication, paper.License, null, FullTextMissingReason.DOCUMENTS_SWITCHED_OFF)
        : new(paper.Publication, paper.License, filePath, null);

    /// <summary>
    /// Whether a file holds a text which AI Studio converted, rather than a document as its database hands it out.
    /// </summary>
    /// <param name="filePath">The file, or its extension alone.</param>
    public static bool IsMarkdown(string filePath) => Path.GetExtension(filePath).Equals(MARKDOWN_EXTENSION, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// In which form a file holds its paper.
    /// </summary>
    /// <param name="filePath">The file.</param>
    /// <returns>The form, or NONE for a file of any other type.</returns>
    public static PaperForm FormOf(string filePath)
    {
        if (IsMarkdown(filePath))
            return PaperForm.WEB_VERSION;

        return Path.GetExtension(filePath).Equals(PDF_EXTENSION, StringComparison.OrdinalIgnoreCase) ? PaperForm.PDF_FILE : PaperForm.NONE;
    }
}