using AIStudio.Tools.Web;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.WebSearch;

internal sealed class WebSearchResultRetrievalService(WebPageRetrievalService webPageRetrievalService)
{
    private static readonly ILogger<WebSearchResultRetrievalService> LOGGER = Program.LOGGER_FACTORY.CreateLogger<WebSearchResultRetrievalService>();

    private const int MAX_PARALLEL_RETRIEVALS = 4;

    /// <summary>
    /// How much of a search service's snippet a hit without a readable page may return.
    /// </summary>
    /// <remarks>
    /// A snippet is a sentence or two by design, so this limit is never reached by a service
    /// behaving as documented. It exists so that one that does not cannot smuggle text past the
    /// content budget, which is a setting the user made and which snippets do not draw from.
    /// </remarks>
    private const int MAX_SNIPPET_CHARACTERS = 1000;

    /// <param name="candidates">The hits of the search.</param>
    /// <param name="pageTimeoutSeconds">The timeout of each page, and of reading the text of a document once more.</param>
    /// <param name="allPagesRetrievalTimeoutSeconds">The timeout of all pages together.</param>
    /// <param name="maxTotalContentCharacters">The character budget of all pages together.</param>
    /// <param name="minContentCharactersPerResult">The characters reserved for each page.</param>
    /// <param name="createDocumentOptions">Decides for the address of a hit whether a document there is read, and how, or null when documents are refused everywhere, as before Web Search could read them.</param>
    /// <param name="isLeftToReadPaper">Whether the address of a hit is a paper which Read Paper reads, so that nothing is loaded from there, or null when no hit is one.</param>
    /// <param name="token">The cancellation token.</param>
    public async Task<WebSearchPageRetrievalResult> RetrieveAsync(
        IReadOnlyList<SearchCandidate> candidates,
        int pageTimeoutSeconds,
        int allPagesRetrievalTimeoutSeconds,
        int maxTotalContentCharacters,
        int minContentCharactersPerResult,
        CancellationToken token,
        Func<Uri, WebDocumentOptions?>? createDocumentOptions = null,
        Func<Uri, bool>? isLeftToReadPaper = null)
    {
        var counters = new RetrievalCounters();
        using var retrievalTimeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        retrievalTimeoutCts.CancelAfter(TimeSpan.FromSeconds(allPagesRetrievalTimeoutSeconds));
        using var retrievalSemaphore = new SemaphoreSlim(MAX_PARALLEL_RETRIEVALS);

        //
        // Started in a loop rather than through a Select: a lambda would capture the semaphore and
        // the timeout source, and a captured disposable outliving its scope is exactly what one
        // cannot see from the call site. Handing them over as arguments keeps that impossible.
        //
        var retrievalTasks = new List<Task<WebSearchPageResult>>(candidates.Count);
        foreach (var candidate in candidates)
        {
            if (isLeftToReadPaper?.Invoke(candidate.RetrievalUrl) is true)
                retrievalTasks.Add(Task.FromResult(new WebSearchPageResult(candidate, null, WebSearchPageRetrievalOutcome.LEFT_TO_READ_PAPER)));
            else
                retrievalTasks.Add(this.RetrieveCandidateAsync(candidate, pageTimeoutSeconds, createDocumentOptions?.Invoke(candidate.RetrievalUrl), retrievalSemaphore, retrievalTimeoutCts, counters, token));
        }

        var retrievedPages = await Task.WhenAll(retrievalTasks);
        token.ThrowIfCancellationRequested();
        var mergedResults = MergeDuplicates(retrievedPages);
        ApplySnippets(mergedResults);
        ApplyContentBudget(mergedResults, maxTotalContentCharacters, minContentCharactersPerResult);
        var statistics = new WebSearchPageRetrievalStatistics(
            counters.Attempted,
            counters.Blocked,
            counters.PageTimedOut,
            counters.HttpError,
            counters.Failed,
            counters.EmptyContent);

        return new WebSearchPageRetrievalResult(mergedResults, counters.RetrievalTimedOut == 1, statistics);
    }

    /// <summary>
    /// Retrieves one search result page, counting how it went.
    /// </summary>
    /// <remarks>
    /// The semaphore and the timeout source belong to the caller, which disposes them once every
    /// retrieval has finished. Passing them in rather than capturing them keeps that ownership
    /// visible: nothing here outlives the call that hands them over.<br/><br/>
    /// Every candidate comes back, whether or not its page could be read. A hit the search
    /// service found is worth reporting even without its content: the model can still name the
    /// page as a place to look, and the snippet often answers the question by itself. Only a
    /// candidate that has nothing left to say is dropped, and that is decided after merging.
    /// </remarks>
    private async Task<WebSearchPageResult> RetrieveCandidateAsync(
        SearchCandidate candidate,
        int pageTimeoutSeconds,
        WebDocumentOptions? documents,
        SemaphoreSlim retrievalSemaphore,
        CancellationTokenSource retrievalTimeoutCts,
        RetrievalCounters counters,
        CancellationToken token)
    {
        var enteredSemaphore = false;
        try
        {
            await retrievalSemaphore.WaitAsync(retrievalTimeoutCts.Token);
            enteredSemaphore = true;
            Interlocked.Increment(ref counters.Attempted);
            var retrievedPage = await webPageRetrievalService.RetrieveAsync(
                candidate.RetrievalUrl,
                new WebPageRetrievalOptions
                {
                    TimeoutSeconds = pageTimeoutSeconds,
                    PublicTargetsOnly = true,
                    Documents = documents,
                },
                retrievalTimeoutCts.Token);
            if (string.IsNullOrWhiteSpace(retrievedPage.ExtractedPage.Markdown))
            {
                Interlocked.Increment(ref counters.EmptyContent);
                return new(candidate, null, WebSearchPageRetrievalOutcome.NO_READABLE_CONTENT);
            }

            return new(candidate, retrievedPage, WebSearchPageRetrievalOutcome.RETRIEVED);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            Interlocked.Exchange(ref counters.RetrievalTimedOut, 1);
            return new(candidate, null, WebSearchPageRetrievalOutcome.RETRIEVAL_TIMED_OUT);
        }
        catch (WebPageAccessBlockedException)
        {
            Interlocked.Increment(ref counters.Blocked);
            return new(candidate, null, WebSearchPageRetrievalOutcome.BLOCKED);
        }
        catch (TimeoutException)
        {
            Interlocked.Increment(ref counters.PageTimedOut);
            return new(candidate, null, WebSearchPageRetrievalOutcome.PAGE_TIMED_OUT);
        }
        catch (WebDocumentUnreadableException exception)
        {
            //
            // Before the general case below: a scanned PDF or a document above the size limit is
            // what reading documents of the web brings along, not something going wrong. It holds
            // no readable content, like a page assembled in the browser, and is logged without the
            // stack trace an error gets:
            //
            Interlocked.Increment(ref counters.EmptyContent);
            LOGGER.LogInformation("Could not read the document of a search result. Reason={Reason}", exception.Message);
            return new(candidate, null, WebSearchPageRetrievalOutcome.UNREADABLE_DOCUMENT);
        }
        catch (WebPageUnsupportedContentTypeException exception)
        {
            //
            // Expected as well: search services list PDFs all the time, and by default, no document
            // which the search found is read, see WebSearchTool.CreateDocumentOptions. It still
            // counts as a failed page in the summary of the search.
            //
            Interlocked.Increment(ref counters.Failed);
            LOGGER.LogInformation("Did not read a search result, because it is neither a web page nor a text. Url={Url}, Reason={Reason}", candidate.RetrievalUrl, exception.Message);
            return new(candidate, null, WebSearchPageRetrievalOutcome.FAILED);
        }
        catch (WebPageHttpErrorException exception)
        {
            //
            // Expected on the web: search services list pages which are gone or refuse readers
            // without a browser. Several pages of one search often answer like this, so only the
            // first one is logged, without a stack trace; the summary of the search counts them all.
            //
            if (Interlocked.Increment(ref counters.HttpError) == 1)
                LOGGER.LogWarning("A search result page answered with HTTP {HttpStatusCode}; the summary of the search counts any further ones. Url={Url}", (int)exception.StatusCode, candidate.RetrievalUrl);

            return new(candidate, null, WebSearchPageRetrievalOutcome.FAILED);
        }
        catch (WebPageUnreachableException exception)
        {
            //
            // Expected as well: a server which closes the connection, often for readers without a
            // browser, or a host which no longer exists. It still counts as a failed page in the
            // summary of the search. Only the first one is logged, without a stack trace, but with
            // its reason, which the message of the request mostly leaves out.
            //
            Interlocked.Increment(ref counters.Failed);
            if (Interlocked.Increment(ref counters.Unreachable) == 1)
                LOGGER.LogWarning("A search result page could not be reached; the summary of the search counts any further ones among the failed pages. Url={Url}, Reason={Reason}", candidate.RetrievalUrl, exception.Reason);

            return new(candidate, null, WebSearchPageRetrievalOutcome.FAILED);
        }
        catch (InvalidOperationException exception)
        {
            //
            // The only outcome here which is not an expected one: a page was blocked on purpose,
            // a timeout is a limit the user set, and an HTTP error or a server out of reach is the
            // doing of the server, but this is something going wrong. It is
            // logged rather than only counted, because a search which quietly returns one result
            // fewer is a search nobody can tell was incomplete.
            //
            Interlocked.Increment(ref counters.Failed);
            LOGGER.LogError(exception, "Reading a search result page failed. Url={Url}", candidate.RetrievalUrl);
            return new(candidate, null, WebSearchPageRetrievalOutcome.FAILED);
        }
        finally
        {
            if (enteredSemaphore)
                retrievalSemaphore.Release();
        }
    }

    private static List<WebSearchPageResult> MergeDuplicates(IEnumerable<WebSearchPageResult> results) => results
        .GroupBy(result => SearchCandidate.NormalizeUrl(result.CitationUrl), StringComparer.Ordinal)
        .Select(group =>
        {
            //
            // A page that was read carries its group even when a hit without one ranked better.
            // The group is one page, and letting a snippet win would throw away the only thing
            // the retrieval accomplished. Its rank and reported title still come from the best
            // hit of the group, because that is what Merge takes from whichever ranked highest.
            //
            var rankedGroup = group.OrderByDescending(result => result.HasPageContent).ThenBy(result => result.Candidate.Rank).ToList();
            var carrier = rankedGroup[0];
            var metadata = carrier.Candidate.Clone();
            foreach (var duplicate in rankedGroup.Skip(1))
                metadata.Merge(duplicate.Candidate);

            return new WebSearchPageResult(metadata, carrier.RetrievedPage, carrier.Outcome);
        })
        .Where(HasSomethingToReport)
        .OrderBy(result => result.Candidate.Rank)
        .ToList();

    /// <summary>
    /// Whether this hit still tells the model something once its page turned out to be
    /// unreadable.
    /// </summary>
    /// <remarks>
    /// Decided after merging, because a hit two services found may owe its title to one of them
    /// and its snippet to the other. What remains here is a bare URL with no title and no
    /// snippet, which costs tokens and says nothing, so it is dropped as it always was. The bare
    /// address of a paper stays, because it is all Read Paper needs.
    /// </remarks>
    private static bool HasSomethingToReport(WebSearchPageResult result) =>
        result.HasPageContent ||
        result.Outcome is WebSearchPageRetrievalOutcome.LEFT_TO_READ_PAPER ||
        !string.IsNullOrWhiteSpace(result.Candidate.Snippet) ||
        !string.IsNullOrWhiteSpace(result.Candidate.Title);

    /// <summary>
    /// Puts the search service's snippet in place of the content of every page that could not
    /// be read.
    /// </summary>
    private static void ApplySnippets(List<WebSearchPageResult> results)
    {
        foreach (var result in results)
        {
            if (result.HasPageContent)
                continue;

            var snippet = result.Candidate.Snippet;
            result.ReturnedMarkdown = snippet.Length <= MAX_SNIPPET_CHARACTERS ? snippet : $"{snippet[..(MAX_SNIPPET_CHARACTERS - 1)].TrimEnd()}…";
        }
    }

    /// <summary>
    /// Shares the content budget between the pages that were read.
    /// </summary>
    /// <remarks>
    /// Only they take part in it. The budget exists so that a few long pages do not crowd each
    /// other out, and a hit returning a snippet has nothing to crowd with: reserving the
    /// per-result minimum for it would let a page nobody could read shorten one somebody can.
    /// The snippets are capped on their own instead.
    /// </remarks>
    internal static void ApplyContentBudget(List<WebSearchPageResult> results, int maxTotalContentCharacters, int minContentCharactersPerResult)
    {
        var pageResults = results.Where(result => result.HasPageContent).ToList();
        var remainingBudget = maxTotalContentCharacters;
        for (var index = 0; index < pageResults.Count; index++)
        {
            var result = pageResults[index];
            var originalMarkdown = result.RetrievedPage!.ExtractedPage.Markdown;
            var remainingResults = pageResults.Count - index - 1;
            var currentBudget = remainingBudget - minContentCharactersPerResult * remainingResults;
            if (originalMarkdown.Length > currentBudget)
            {
                result.ReturnedMarkdown = MarkdownTruncator.Truncate(originalMarkdown, currentBudget);
                result.ContentTruncated = true;
            }
            else
            {
                result.ReturnedMarkdown = originalMarkdown;

                // A document was cut while its text was read, at the whole budget, or lost parts the runtime could not read, so it may fit here and still be incomplete:
                result.ContentTruncated = result.RetrievedPage.IsCutAtCharacterLimit || result.RetrievedPage.HasUnreadableParts;
            }

            remainingBudget -= result.ReturnedMarkdown.Length;
        }
    }

    /// <summary>
    /// What became of the pages of one search, counted while they are fetched in parallel.
    /// </summary>
    /// <remarks>
    /// Public fields rather than properties, because the retrievals count through Interlocked,
    /// which needs a reference to the storage itself.<br/><br/>
    /// These count retrievals, while the outcome on each result describes one hit. The two do
    /// not have to agree: two hits leading to the same page are two retrievals and one result.
    /// </remarks>
    private sealed class RetrievalCounters
    {
        public int Attempted;
        public int Blocked;
        public int PageTimedOut;
        public int HttpError;
        public int Failed;
        public int Unreachable;
        public int EmptyContent;
        public int RetrievalTimedOut;
    }
}