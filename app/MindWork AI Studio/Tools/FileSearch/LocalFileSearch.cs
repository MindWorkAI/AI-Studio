namespace AIStudio.Tools.FileSearch;

/// <summary>
/// Searches folders on this computer for files by their names and the time of their last change,
/// without ever reading a file.
/// </summary>
/// <remarks>
/// Hidden files and folders, the metadata of operating systems, and whatever the exclusion list
/// names are always left out, see FolderFileSelection; a pattern which begins with a dot finds no
/// hidden file either. Selectors such as :text: are refused, since they judge a file by its content.
///
/// The order of the files is fixed, see DirectoryFileTraversal, so a caller pages through them
/// without keeping any state: each page searches again and skips what the pages before returned.
/// A search ends after its time budget, with what it found until then.
/// </remarks>
internal static class LocalFileSearch
{
    /// <summary>
    /// The most files on a page.
    /// </summary>
    public const int HITS_PER_PAGE = 50;

    /// <summary>
    /// The last page a search returns. Beyond a thousand files, a narrower pattern serves better
    /// than turning pages, and the search for the newest files keeps no more than that in memory.
    /// </summary>
    public const int MAX_PAGE = 20;

    /// <summary>
    /// How long a search may take, a slow network drive or a huge home folder included.
    /// </summary>
    public static readonly TimeSpan TIME_BUDGET = TimeSpan.FromSeconds(15);

    private static readonly Comparer<FileSearchHit> NEWEST_FIRST = Comparer<FileSearchHit>.Create(CompareNewestFirst);

    private static readonly Comparer<FileSearchHit> LAST_OF_NEWEST_FIRST = Comparer<FileSearchHit>.Create((first, second) => CompareNewestFirst(second, first));

    /// <summary>
    /// Searches on a thread of its own, within TIME_BUDGET.
    /// </summary>
    /// <param name="request">What to look for, and where.</param>
    /// <param name="token">Cancels the search; unlike the time budget, it ends with an OperationCanceledException.</param>
    /// <returns>The page the request asks for.</returns>
    public static async Task<FileSearchResult> SearchAsync(FileSearchRequest request, CancellationToken token)
    {
        using var timeBudget = new CancellationTokenSource(TIME_BUDGET);
        return await Task.Run(() => Search(request, timeBudget.Token, token), token);
    }

    /// <summary>
    /// Searches on the calling thread.
    /// </summary>
    /// <param name="request">What to look for, and where.</param>
    /// <param name="timeBudget">Cancelled once the search ran out of time; then it returns what it found until then.</param>
    /// <param name="token">Cancels the search; unlike the time budget, it ends with an OperationCanceledException.</param>
    /// <returns>The page the request asks for.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The page lies outside of 1 to MAX_PAGE.</exception>
    /// <exception cref="ArgumentException">A pattern is a selector, which would read files.</exception>
    internal static FileSearchResult Search(FileSearchRequest request, CancellationToken timeBudget, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(request.Page, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(request.Page, MAX_PAGE);
        if (request.NamePatterns.Any(FileNamePatterns.IsSelector))
            throw new ArgumentException("A selector judges files by their content, which the file search never reads.", nameof(request));

        using var timeBudgetOrCancellation = CancellationTokenSource.CreateLinkedTokenSource(timeBudget, token);
        var collector = new PageCollector(request.Order, request.Page);
        var inaccessibleFolderCount = 0;
        var timeBudgetExpired = false;
        try
        {
            foreach (var hit in EnumerateHits(request, () => inaccessibleFolderCount++, timeBudgetOrCancellation.Token))
                if (!collector.Add(hit))
                    break;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            timeBudgetExpired = true;
        }

        return new FileSearchResult(collector.GetPageHits(), request.Page, collector.HasMore, inaccessibleFolderCount, timeBudgetExpired);
    }

    private static IEnumerable<FileSearchHit> EnumerateHits(FileSearchRequest request, Action reportInaccessibleFolder, CancellationToken token)
    {
        var selection = new FolderFileSelection(request.NamePatterns, request.Exclusions, true, false, int.MaxValue);
        var starts = request.Starts.DistinctBy(start => start.FolderPath, PathTools.COMPARER).ToList();
        var startPaths = starts.Select(start => start.FolderPath).ToHashSet(PathTools.COMPARER);
        foreach (var start in starts)
        {
            //
            // A folder to search which lies inside another one is searched on its own, under its own
            // label. The other one does not enter it, so no file shows up twice:
            //
            var entries = selection.EnumerateCandidateEntries(
                start.FolderPath,
                includeDirectory: folderPath => !startPaths.Contains(folderPath),
                reportInaccessibleDirectory: (_, _) => reportInaccessibleFolder(),
                token: token);

            foreach (var entry in entries)
            {
                if (!selection.Selects(entry.FullName))
                    continue;

                var hit = TryCreateHit(start.Root, entry, request);
                if (hit is not null)
                    yield return hit;
            }
        }
    }

    private static FileSearchHit? TryCreateHit(FileSearchRoot root, FileInfo entry, FileSearchRequest request)
    {
        try
        {
            //
            // A pattern which begins with a dot selects hidden files in other folder-based features,
            // e.g., .gitignore. The file search never returns one:
            //
            if (DirectoryFileTraversal.IsHidden(entry))
                return null;

            var lastModifiedUtc = entry.LastWriteTimeUtc;
            if (request.ModifiedFromUtc is { } modifiedFromUtc && lastModifiedUtc < modifiedFromUtc)
                return null;

            if (request.ModifiedUntilUtc is { } modifiedUntilUtc && lastModifiedUtc >= modifiedUntilUtc)
                return null;

            return new FileSearchHit(root, DisplayPathOf(root, entry.FullName), entry.FullName, entry.Length, lastModifiedUtc);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The file vanished meanwhile, or it is a link to a file which does not exist:
            return null;
        }
    }

    private static string DisplayPathOf(FileSearchRoot root, string fullPath)
    {
        var relativePath = Path.GetRelativePath(root.FolderPath, fullPath).Replace(Path.DirectorySeparatorChar, '/');
        return root.Label.EndsWith('/') ? root.Label + relativePath : $"{root.Label}/{relativePath}";
    }

    private static int CompareNewestFirst(FileSearchHit first, FileSearchHit second)
    {
        var byTime = second.LastModifiedUtc.CompareTo(first.LastModifiedUtc);
        return byTime != 0 ? byTime : string.CompareOrdinal(first.DisplayPath, second.DisplayPath);
    }

    /// <summary>
    /// Keeps what a page needs while the hits come in.
    /// </summary>
    /// <remarks>
    /// In the order of the folders, it skips the hits of the pages before and stops after the first
    /// hit beyond the page. For the newest files, it keeps only the newest of all pages up to this
    /// one, plus one to tell whether more exist, in a heap whose top is the one to drop next.
    /// </remarks>
    /// <param name="order">The order of the files.</param>
    /// <param name="page">The page, starting at 1.</param>
    private sealed class PageCollector(FileSearchOrder order, int page)
    {
        private readonly int pageEnd = page * HITS_PER_PAGE;
        private readonly int skippedHitCount = (page - 1) * HITS_PER_PAGE;
        private readonly List<FileSearchHit> hitsInPathOrder = new(HITS_PER_PAGE);
        private readonly PriorityQueue<FileSearchHit, FileSearchHit> newestHits = new(LAST_OF_NEWEST_FIRST);
        private int seenHitCount;
        private bool hasMoreInPathOrder;

        /// <summary>
        /// Whether hits exist beyond the page.
        /// </summary>
        public bool HasMore => order is FileSearchOrder.NEWEST_FIRST ? this.newestHits.Count > this.pageEnd : this.hasMoreInPathOrder;

        /// <summary>
        /// Takes a hit.
        /// </summary>
        /// <param name="hit">The hit.</param>
        /// <returns>Whether more hits are needed.</returns>
        public bool Add(FileSearchHit hit)
        {
            if (order is FileSearchOrder.NEWEST_FIRST)
            {
                if (this.newestHits.Count <= this.pageEnd)
                    this.newestHits.Enqueue(hit, hit);
                else
                    this.newestHits.EnqueueDequeue(hit, hit);

                return true;
            }

            if (this.seenHitCount++ < this.skippedHitCount)
                return true;

            if (this.hitsInPathOrder.Count < HITS_PER_PAGE)
            {
                this.hitsInPathOrder.Add(hit);
                return true;
            }

            this.hasMoreInPathOrder = true;
            return false;
        }

        /// <summary>
        /// The hits of the page, in their order.
        /// </summary>
        public IReadOnlyList<FileSearchHit> GetPageHits() => order is FileSearchOrder.NEWEST_FIRST
            ? this.newestHits.UnorderedItems
                .Select(item => item.Element)
                .Order(NEWEST_FIRST)
                .Skip(this.skippedHitCount)
                .Take(HITS_PER_PAGE)
                .ToList()
            : this.hitsInPathOrder;
    }
}