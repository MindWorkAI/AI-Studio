using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// How a mailbox stood when the last run got through all of it, so that the next one opens only the folders which changed.
/// </summary>
/// <remarks>
/// Telling how a folder stands costs the server next to nothing, while going through one takes several
/// commands, and most syncs find nothing new in any of them.<br/><br/>
/// The baseline is only a shortcut. What it cannot answer for certain counts as changed, and a run
/// without one goes through every folder, as if there were no baselines at all. It therefore lives in
/// memory alone: after a start, the first sync goes through everything.<br/><br/>
/// Some changes leave no trace in what the server tells about a folder. Without CONDSTORE, that is a
/// changed flag, such as the star, and with every server a mail which falls out of the period of the
/// mailbox. A full pass finds these, cf. FULL_PASS_INTERVAL.<br/><br/>
/// Only a run which got through the whole mailbox leaves a baseline, its removals included, and
/// without a mail which failed for a reason which may pass: such a mail is tried again during the next
/// run, whose folder would not count as changed. A mail which cannot be read for good keeps no folder
/// from being unchanged.
/// </remarks>
/// <param name="Scope">Which mails the run worked with.</param>
/// <param name="LastFullPassUtc">When the last run which opened every folder started.</param>
/// <param name="Folders">The folders by their full names. One whose state the server did not tell is missing.</param>
internal sealed record MailboxBaseline(MailboxBaselineScope Scope, DateTimeOffset LastFullPassUtc, IReadOnlyDictionary<string, MailFolderBaseline> Folders)
{
    /// <summary>
    /// How long after the last full pass a run opens every folder again.
    /// </summary>
    internal static readonly TimeSpan FULL_PASS_INTERVAL = TimeSpan.FromHours(1);

    /// <summary>
    /// Whether a run may leave out the folders which did not change since this baseline.
    /// </summary>
    /// <remarks>
    /// Only the runs which AI Studio starts on its own do so. Who asks for a refresh wants everything
    /// to be looked at, perhaps because something is missing from the index.
    /// </remarks>
    /// <param name="refreshMode">Why the run was asked for.</param>
    /// <param name="scope">Which mails the run works with.</param>
    /// <param name="nowUtc">The current time.</param>
    /// <returns>True when the run may be a partial pass, false when it has to be a full one.</returns>
    public bool AllowsPartialPass(DataSourceEmbeddingRefreshMode refreshMode, MailboxBaselineScope scope, DateTimeOffset nowUtc)
    {
        if (refreshMode is not (DataSourceEmbeddingRefreshMode.INTERVAL_CHECK or DataSourceEmbeddingRefreshMode.SERVER_NOTIFICATION or DataSourceEmbeddingRefreshMode.CONTINUATION or DataSourceEmbeddingRefreshMode.TOOL_REQUEST))
            return false;

        return this.Scope == scope && !this.IsFullPassDue(nowUtc);
    }

    /// <summary>
    /// Whether the last full pass is so long ago that the next run has to open every folder.
    /// </summary>
    /// <remarks>
    /// A clock which was set back would put the next full pass off, so a last one in the future counts
    /// as too long ago as well.
    /// </remarks>
    /// <param name="nowUtc">The current time.</param>
    /// <returns>True when a full pass is due.</returns>
    public bool IsFullPassDue(DateTimeOffset nowUtc)
    {
        var sinceLastFullPass = nowUtc - this.LastFullPassUtc;
        return sinceLastFullPass < TimeSpan.Zero || sinceLastFullPass >= FULL_PASS_INTERVAL;
    }

    /// <summary>
    /// Compares how a folder stands with how it stood, as far as the server tells.
    /// </summary>
    /// <remarks>
    /// UIDNEXT rises with every mail which arrives, the count of mails falls with every one which goes,
    /// and the count of unread ones changes when somebody reads one. HIGHESTMODSEQ tells about any
    /// change, but only with CONDSTORE. Its absence on both sides therefore counts as equal, while a
    /// server which does not tell UIDNEXT leaves too much open.
    /// </remarks>
    /// <param name="folderPath">The full name of the folder.</param>
    /// <param name="state">What the server told about it now, before anything opened it, or null when it did not.</param>
    /// <returns>Whether the folder changed, as far as that can be told.</returns>
    public MailFolderComparison Compare(string folderPath, MailFolderState? state)
    {
        if (state is null)
            return MailFolderComparison.UNKNOWN;

        if (!this.Folders.TryGetValue(folderPath, out var folderBaseline))
            return MailFolderComparison.CHANGED;

        if (folderBaseline.State != state)
            return state.HighestModSeq is null && folderBaseline.State with { UnseenCount = state.UnseenCount } == state
                ? MailFolderComparison.ONLY_READ_STATUS_CHANGED
                : MailFolderComparison.CHANGED;

        return state.UidNext is null ? MailFolderComparison.UNKNOWN : MailFolderComparison.UNCHANGED;
    }

    /// <summary>
    /// Finds out whether a folder still stands as it did when the last run got through it.
    /// </summary>
    /// <remarks>
    /// Not only what the server tells has to be the same, cf. Compare. What the index holds has to fit
    /// as well: it knows the folder, under the same UIDVALIDITY and for
    /// the same purpose, and got through it once. The index may have been discarded since the last run,
    /// and the drafts belong into the index however old they are.
    /// </remarks>
    /// <param name="folder">The folder as the server lists it.</param>
    /// <param name="state">What the server told about it now, before anything opened it, or null when it did not.</param>
    /// <param name="storedFolder">The folder as the index stores it, or null when the index does not know it.</param>
    /// <returns>How the folder stood and stands, or null when it has to be opened.</returns>
    public MailFolderBaseline? FindUnchanged(MailServerFolder folder, MailFolderState? state, MailFolderRecord? storedFolder)
    {
        if (state is null || this.Compare(folder.FullName, state) is not MailFolderComparison.UNCHANGED)
            return null;

        if (storedFolder?.InitialSyncCompletedUtc is null || storedFolder.UidValidity != state.UidValidity || storedFolder.SpecialUse != folder.SpecialUse)
            return null;

        return this.Folders[folder.FullName];
    }
}