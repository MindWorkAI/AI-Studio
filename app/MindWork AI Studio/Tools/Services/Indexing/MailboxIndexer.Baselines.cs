using System.Collections.Concurrent;

using AIStudio.Tools.Databases.IndexStore;

namespace AIStudio.Tools.Services.Indexing;

/// <remarks>
/// What one run remembers for the next: how every folder stood, so that only those which changed are
/// opened, cf. MailboxBaseline.
/// </remarks>
internal sealed partial class MailboxIndexer
{
    /// <summary>
    /// How many of the folders with something to do the log describes one by one.
    /// </summary>
    private const int MAX_LOGGED_FOLDERS = 5;

    /// <summary>
    /// How the mailboxes stood when their last run got through them, by their ids.
    /// </summary>
    private readonly ConcurrentDictionary<string, MailboxBaseline> baselines = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// When the watches found the mailboxes unchanged since their last sync, by their ids.
    /// </summary>
    /// <remarks>
    /// Only in memory. A watch looks every few minutes, and the index store has nothing to gain from
    /// a time which the next sync replaces anyway.
    /// </remarks>
    private readonly ConcurrentDictionary<string, DateTimeOffset> upToDateTimes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// When the index of a mailbox last held everything the server had: after a sync, or when its watch found nothing new.
    /// </summary>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <param name="syncState">What the index store knows about the last sync.</param>
    /// <returns>The later one of both times, or null when the mailbox was never synced completely.</returns>
    private DateTimeOffset? GetLastSyncUtc(string mailboxId, MailboxSyncState syncState) =>
        syncState.LastSyncCompletedUtc is { } lastSyncUtc && this.upToDateTimes.TryGetValue(mailboxId, out var upToDateUtc) && upToDateUtc > lastSyncUtc
            ? upToDateUtc
            : syncState.LastSyncCompletedUtc;

    /// <summary>
    /// Takes what the last run of a mailbox left, when this one may be a partial pass.
    /// </summary>
    /// <remarks>
    /// It is gone from then on, whatever becomes of this run: one which stops halfway leaves nothing
    /// to compare with, and the next one opens every folder.
    /// </remarks>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <param name="refreshMode">Why the run was asked for.</param>
    /// <param name="scope">Which mails the run works with.</param>
    /// <param name="nowUtc">The current time.</param>
    /// <returns>The baseline to compare the folders with, or null when the run has to open every folder.</returns>
    private MailboxBaseline? TakeBaseline(string mailboxId, DataSourceEmbeddingRefreshMode refreshMode, MailboxBaselineScope scope, DateTimeOffset nowUtc) =>
        this.baselines.TryRemove(mailboxId, out var baseline) && baseline.AllowsPartialPass(refreshMode, scope, nowUtc) ? baseline : null;

    /// <summary>
    /// Remembers how the folders of a mailbox stood, once a run got through all of them.
    /// </summary>
    /// <remarks>
    /// Not when a mail failed for a reason which may pass, e.g., since the embedding provider was out
    /// of reach. Its folder would count as unchanged, and nothing would try the mail again.
    /// </remarks>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <param name="scope">Which mails the run worked with.</param>
    /// <param name="lastFullPassUtc">When the last run which opened every folder started.</param>
    /// <param name="plannedFolders">All folders of the mailbox.</param>
    /// <param name="progress">What became of the mails.</param>
    /// <returns>The baseline, or null when the run left none.</returns>
    private MailboxBaseline? KeepBaseline(string mailboxId, MailboxBaselineScope scope, DateTimeOffset lastFullPassUtc, IReadOnlyList<PlannedFolder> plannedFolders, DocumentRunProgress progress)
    {
        if (progress.FailedDocuments > 0)
            return null;

        var folders = new Dictionary<string, MailFolderBaseline>(plannedFolders.Count, StringComparer.Ordinal);
        foreach (var folder in plannedFolders)
            if (folder.StateBeforeOpening is { } state)
                folders[folder.Folder.FullName] = new(state, folder.IndexedUidCount);

        var baseline = new MailboxBaseline(scope, lastFullPassUtc, folders);
        this.baselines[mailboxId] = baseline;
        return baseline;
    }

    /// <summary>
    /// Writes into the log what the first pass found, in one line for all folders.
    /// </summary>
    /// <remarks>
    /// The folders are numbered in the order the sync works through them, since the log never names one.
    /// </remarks>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <param name="plannedFolders">All folders of the mailbox.</param>
    /// <param name="isFullPass">Whether the run opened every folder.</param>
    private void LogPlan(string mailboxId, IReadOnlyList<PlannedFolder> plannedFolders, bool isFullPass)
    {
        var busyFolders = plannedFolders
            .Select((folder, index) => new { Number = index + 1, NewMails = folder.Plan.NewUids.Count, GoneMails = folder.Plan.GoneUids.Count })
            .Where(folder => folder.NewMails > 0 || folder.GoneMails > 0)
            .ToList();

        var examples = busyFolders.Count is 0
            ? "none"
            : string.Join(", ", busyFolders.Take(MAX_LOGGED_FOLDERS).Select(folder => $"folder {folder.Number} ({folder.NewMails} new, {folder.GoneMails} gone)"));

        logger.LogDebug(
            "Planned the sync of mailbox '{MailboxId}'. FullPass={IsFullPass}, Folders={FolderCount}, OpenedFolders={OpenedFolderCount}, FoldersWithFlagCheck={FlagCheckCount}, New={NewMails}, Gone={GoneMails}, Kept={KeptMails}, FoldersWithNewOrGoneMails={BusyFolderCount}, Examples={Examples}.",
            mailboxId,
            isFullPass,
            plannedFolders.Count,
            plannedFolders.Count(folder => !folder.IsUnchanged),
            plannedFolders.Count(folder => folder.Plan.ChecksFlags),
            busyFolders.Sum(folder => folder.NewMails),
            busyFolders.Sum(folder => folder.GoneMails),
            plannedFolders.Sum(folder => folder.Plan.KeptUids.Count),
            busyFolders.Count,
            examples);
    }
}