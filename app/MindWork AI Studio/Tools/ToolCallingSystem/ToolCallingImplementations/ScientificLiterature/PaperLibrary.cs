using AIStudio.Tools.RAG;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// Gets a paper for the tools: out of the cache, or else from its database.
/// </summary>
/// <remarks>
/// Every request counts against the limits of the database, so nothing is asked twice: a paper in the cache takes no request
/// at all once its version is known, and several chats which want the same paper at once share the load. Only somebody who
/// wants the document of a paper which was read as a web page before, or the other way around, loads it once more. Without a
/// version, the database is asked for the latest one, but not again within a day.<br/><br/>
///
/// When the database does not answer, such as without a connection to the internet, whatever is in the cache has to do.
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
    /// <exception cref="ScholarlyDatabaseException">The database did not answer, and the cache does not hold the paper.</exception>
    public async Task<LoadedPaper?> LoadAsync(PaperReference reference, WebDocumentSettings documents, Action<ToolProgress> reportProgress, CancellationToken token)
    {
        var provider = reference.Provider;

        // Where the settings allow no documents, the other form is all there is:
        var wantsDocument = reference.WantsDocument && documents.Access is not DocumentAccess.OFF;
        var keptPaper = await this.FindKeptAsync(reference, token);

        // The text of a version never changes, but only the database knows which one is the latest:
        var wantedPaper = keptPaper is not null && (reference.Version is not null || cache.IsLatestVersion(keptPaper)) ? keptPaper : null;
        if (wantedPaper?.FindFile(wantsDocument) is { } keptFile)
            return this.ReadKept(provider, wantedPaper, keptFile, documents);

        var publication = wantedPaper?.Publication;
        try
        {
            publication ??= await provider.FindPublicationAsync(reference, reportProgress, token);
            if (publication is null)
                return null;

            var paper = await this.LoadFullTextAsync(provider, publication, wantsDocument, documents, reportProgress, token);
            if (reference.Version is null && wantedPaper is null)
                await cache.NoteLatestVersionAsync(provider.SettingsGroup, publication.Id, token);

            return paper;
        }
        catch (ScholarlyDatabaseException exception) when (keptPaper is not null && FindSubstitute(keptPaper, wantsDocument, documents) is { } substitute)
        {
            // The database may have named the latest version before it failed to hand out the text:
            var mayBeOutdated = publication?.Id != keptPaper.Publication.Id;
            logger.LogInformation("A database did not answer, so a paper which is there already has to do. Database={Database}, Failure={Failure}, MayBeOutdated={MayBeOutdated}", provider.Name, exception.Failure, mayBeOutdated);
            return this.ReadKept(provider, keptPaper, substitute, documents) with { MayBeOutdated = mayBeOutdated };
        }
    }

    /// <summary>
    /// Finds the version of a paper in the cache which a reference names, or else the latest one there.
    /// </summary>
    private async Task<CachedPaper?> FindKeptAsync(PaperReference reference, CancellationToken token)
    {
        if (reference.Version is not null)
            return await cache.TryFindAsync(reference.Provider.SettingsGroup, reference.Id, token);

        var papers = await cache.FindAllAsync(reference.Provider.SettingsGroup, reference.IdOfAllVersions, token);
        return papers.Where(paper => VersionOf(paper) is not null).MaxBy(VersionOf);

        // The database reads its IDs itself, so another paper whose ID only starts alike is none of the versions:
        int? VersionOf(CachedPaper paper) => reference.Provider.FindReference(paper.Publication.Id) is { } keptReference && keptReference.IdOfAllVersions == reference.IdOfAllVersions ? keptReference.Version : null;
    }

    /// <summary>
    /// Loads the full text of a paper, together with everybody who wants the same.
    /// </summary>
    private async Task<LoadedPaper> LoadFullTextAsync(IPaperProvider provider, Publication publication, bool wantsDocument, WebDocumentSettings documents, Action<ToolProgress> reportProgress, CancellationToken token)
    {
        return await this.loads.RunAsync(wantsDocument ? provider.GetDocumentAddress(publication.Id) : publication.Id, async loadToken =>
        {
            // Without a version in the reference, or when another chat was faster, the cache may still have it:
            if (await cache.TryFindAsync(provider.SettingsGroup, publication.Id, loadToken) is { } paper && paper.FindFile(wantsDocument) is { } keptFile)
                return this.ReadKept(provider, paper, keptFile, documents);

            var fullText = await provider.LoadFullTextAsync(publication, wantsDocument, documents, reportProgress, loadToken);
            if (fullText.FilePath is not { } filePath)
            {
                logger.LogInformation("A paper has no full text to read. Database={Database}, Reason={Reason}", provider.Name, fullText.MissingBecause);
                return new(publication, null, null, fullText.MissingBecause);
            }

            try
            {
                // A document which nobody asked for tells that there is no other form:
                var isDocument = !IsMarkdown(fullText.FileExtension);
                var addedPaper = await cache.AddAsync(provider.SettingsGroup, publication, fullText.License, filePath, fullText.FileExtension, isDocument && !wantsDocument, loadToken);
                logger.LogInformation("A paper was loaded from its database. Database={Database}, IsDocument={IsDocument}", provider.Name, isDocument);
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
    /// Finds a file of a paper for whoever cannot get the wanted one. Any form is better than none.
    /// </summary>
    private static string? FindSubstitute(CachedPaper paper, bool wantsDocument, WebDocumentSettings documents) =>
        paper.FindFile(wantsDocument) ?? paper.WebVersionPath ?? (documents.Access is DocumentAccess.OFF ? null : paper.DocumentPath);

    /// <summary>
    /// Hands out a paper of the cache, which stays for another while.
    /// </summary>
    private LoadedPaper ReadKept(IPaperProvider provider, CachedPaper paper, string filePath, WebDocumentSettings documents)
    {
        cache.MarkAsUsed(filePath);
        logger.LogInformation("A paper is there already, so it is not loaded again. Database={Database}, IsDocument={IsDocument}", provider.Name, !IsMarkdown(filePath));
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