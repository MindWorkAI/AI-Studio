using AIStudio.Settings.DataModel;
using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// Notices changes in one mailbox between two runs, over the connection the last run signed in with.
/// </summary>
/// <remarks>
/// A server announces changes only in the one folder which is open. So the watch waits for
/// announcements in the most important one, and compares the folders with what the last run left
/// after every wait, cf. MailboxBaseline: all of them when the server tells about them in one answer,
/// and otherwise the watched one, with all others following within the sync interval.<br/><br/>
/// The comparison alone decides whether something changed; an announcement only makes it come
/// earlier. Some servers announce late, some forget to, and some announce what is none. What a run
/// could find out only at a high cost waits for the next sync at the interval, cf.
/// MailFolderComparison.ONLY_READ_STATUS_CHANGED.<br/><br/>
/// It asks for one run and then waits for that run to take the connection. It never signs in itself.
/// Every refused sign-in brings an account closer to being locked, so there is one place only which
/// does it, cf. MailboxSignIn. When the connection breaks, the watch ends, and a run signs in anew.<br/><br/>
/// A network which drops every connection after a while would make this sign in again and again. After
/// MAX_EARLY_BREAKS connections in a row which did not even last for one sync interval, the watch
/// gives up, and only the syncs at the interval go on. So AI Studio never signs in more often than
/// it would without a watch.
/// </remarks>
/// <param name="mailboxId">The id of the mailbox.</param>
/// <param name="timings">How often to look at the mailbox.</param>
/// <param name="logger">The logger of the embedding service.</param>
internal sealed class MailboxWatch(string mailboxId, MailboxWatchTimings timings, ILogger logger)
{
    /// <summary>
    /// How many connections in a row may break early until the watch gives up.
    /// </summary>
    internal const int MAX_EARLY_BREAKS = 3;

    private readonly Lock stateLock = new();
    private WatchSession? session;
    private bool isStopped;
    private int earlyBreaks;
    private MailboxWatchKind loggedKind = MailboxWatchKind.NONE;

    /// <summary>
    /// Whether the watch waits with a connection right now.
    /// </summary>
    public bool HoldsConnection
    {
        get
        {
            lock (this.stateLock)
                return this.session is not null;
        }
    }

    /// <summary>
    /// When the next announcement may be looked into, cf. MailboxWatchTimings.AnnouncementDistance.
    /// </summary>
    private DateTimeOffset nextAnnouncementUtc = DateTimeOffset.MinValue;

    /// <summary>
    /// One connection the watch waits with, until a run takes it, or it breaks.
    /// </summary>
    /// <remarks>
    /// Whoever takes the session out of the watch owns its connection from then on: a run, somebody
    /// who borrows it, somebody who stops the watch, or the session itself after its connection broke.
    /// </remarks>
    private sealed class WatchSession(ImapMailboxConnector connector, WatchedMailbox watched, MailboxWatchCallbacks callbacks)
    {
        public ImapMailboxConnector Connector => connector;

        public WatchedMailbox Watched => watched;

        public MailboxWatchCallbacks Callbacks => callbacks;

        public CancellationTokenSource StopSource { get; } = new();

        /// <summary>
        /// The waiting and comparing. It ends without an exception, whatever happens.
        /// </summary>
        public Task Waiting { get; set; } = Task.CompletedTask;

        /// <summary>
        /// Whether the connection broke while somebody took the session.
        /// </summary>
        public bool IsBroken { get; set; }

        /// <summary>
        /// Whether a run was asked for, so that there is nothing left to compare.
        /// </summary>
        public bool IsRunRequested { get; set; }

        /// <summary>
        /// When all folders were last asked about and stood as the last run left them, or null once one of them did not.
        /// </summary>
        public DateTimeOffset? UpToDateUtc { get; set; } = watched.ComparedUtc;

        /// <summary>
        /// When all folders were last asked about, whatever came of it.
        /// </summary>
        public DateTimeOffset ComparedUtc { get; set; } = watched.ComparedUtc;

        /// <summary>
        /// How the watched folder stood when the server was asked last, or null when that says nothing.
        /// </summary>
        public MailFolderState? KnownState { get; set; } = watched.Baseline?.Folders.GetValueOrDefault(watched.FolderPath)?.State;
    }

    /// <summary>
    /// Takes over the connection of a run and waits with it for changes.
    /// </summary>
    /// <param name="connector">The connection, signed in. It belongs to the watch from now on, whatever this method does with it.</param>
    /// <param name="watched">What the run left.</param>
    /// <param name="callbacks">Whom to ask and tell.</param>
    public async Task KeepAsync(ImapMailboxConnector connector, WatchedMailbox watched, MailboxWatchCallbacks callbacks)
    {
        if (!await this.TryBeginAsync(new(connector, watched, callbacks)))
            return;

        if (watched.Baseline is not null)
            this.LogKind(connector.SupportsAnnouncements ? MailboxWatchKind.SERVER_ANNOUNCES : MailboxWatchKind.SERVER_IS_ASKED);
        else if (!watched.HasMoreToDo)
            this.LogKind(MailboxWatchKind.ONLY_SYNCS);
    }

    /// <summary>
    /// Ends the waiting and hands the connection over, together with what the watch knew.
    /// </summary>
    /// <param name="mailbox">The settings the caller works with.</param>
    /// <param name="token">The cancellation token of the caller.</param>
    /// <returns>The connection, which now belongs to the caller, or null when there is none which still answers and fits the settings. Then the caller signs in.</returns>
    public async Task<TakenMailboxConnection?> TakeAsync(DataSourceMailbox mailbox, CancellationToken token)
    {
        if (await this.EndSessionAsync() is not { } ended)
            return null;

        var connector = ended.Connector;
        if (!ended.IsBroken && !ended.Watched.HasSameSignIn(mailbox))
        {
            await this.CloseAsync(connector);
            return null;
        }

        try
        {
            if (!ended.IsBroken && await connector.IsAliveAsync(token))
                return new(connector, ended.Watched, ended.UpToDateUtc, ended.ComparedUtc, ended.KnownState, ended.IsRunRequested);
        }
        catch
        {
            await this.CloseAsync(connector);
            throw;
        }

        this.RecordBreak(connector, "whoever wanted to go on with it got no answer");
        await this.CloseAsync(connector);
        return null;
    }

    /// <summary>
    /// Takes a connection back from somebody who borrowed it, and goes on where the watch stopped.
    /// </summary>
    /// <remarks>
    /// Whoever borrows a connection leaves the index as it is, so everything the watch knew still
    /// holds, and no comparison is due earlier. A mail which arrived in the meantime shows as soon as
    /// the watched folder is open again, since it is compared with what was known about it.
    /// </remarks>
    /// <param name="taken">The connection, which still works. It belongs to the watch from now on, whatever this method does with it.</param>
    /// <param name="callbacks">Whom to ask and tell.</param>
    public Task GiveBackAsync(TakenMailboxConnection taken, MailboxWatchCallbacks callbacks) => this.TryBeginAsync(new(taken.Connector, taken.Watched, callbacks)
    {
        UpToDateUtc = taken.UpToDateUtc,
        ComparedUtc = taken.ComparedUtc,
        KnownState = taken.KnownState,
        IsRunRequested = taken.IsRunRequested,
    });

    /// <summary>
    /// Closes a connection which broke, or can no longer be relied on, while somebody had borrowed it.
    /// </summary>
    /// <param name="taken">The connection.</param>
    /// <param name="callbacks">Whom to tell, so that a run signs in anew.</param>
    public async Task DropAsync(TakenMailboxConnection taken, MailboxWatchCallbacks callbacks)
    {
        this.RecordBreak(taken.Connector, "whoever borrowed it could not go on with it");
        await this.CloseAsync(taken.Connector);
        this.ReportConnectionLost(callbacks);
    }

    /// <summary>
    /// Asks for a run which signs in anew, unless the connections break too often.
    /// </summary>
    /// <param name="callbacks">Whom to tell.</param>
    public void ReportConnectionLost(MailboxWatchCallbacks callbacks)
    {
        lock (this.stateLock)
            if (this.isStopped || this.earlyBreaks >= MAX_EARLY_BREAKS)
                return;

        callbacks.ReportConnectionLost(mailboxId);
    }

    /// <summary>
    /// Ends the waiting and the connection, e.g., since the next run signs in anew.
    /// </summary>
    public async Task EndAsync()
    {
        if (await this.EndSessionAsync() is { } ended)
            await this.CloseAsync(ended.Connector);
    }

    /// <summary>
    /// Ends the watch for good. The connection closes in the background.
    /// </summary>
    public void Stop()
    {
        lock (this.stateLock)
            this.isStopped = true;

        // Neither ending the session nor closing the connection throws:
        _ = this.EndAsync();
    }

    /// <summary>
    /// Forgets that connections broke, so that the watch tries again after it gave up.
    /// </summary>
    public void ForgetBreaks()
    {
        lock (this.stateLock)
            this.earlyBreaks = 0;
    }

    /// <summary>
    /// Whether the watch knows that a sync at the interval would find nothing.
    /// </summary>
    /// <remarks>
    /// Everything goes by the clock of the system. After the computer slept, the last comparison is
    /// too long ago, so the next sync at the interval runs and finds out whether the connection still
    /// works.
    /// </remarks>
    /// <param name="nowUtc">The current time.</param>
    /// <returns>True when all folders were compared within the last sync interval, nothing changed, and no full pass is due.</returns>
    public bool IsUpToDate(DateTimeOffset nowUtc)
    {
        lock (this.stateLock)
        {
            if (this.session is not { Watched.Baseline: { } baseline, UpToDateUtc: { } upToDateUtc })
                return false;

            var sinceLastComparison = nowUtc - upToDateUtc;
            return sinceLastComparison >= TimeSpan.Zero && sinceLastComparison <= timings.SyncInterval && !baseline.IsFullPassDue(nowUtc);
        }
    }

    /// <summary>
    /// Begins to wait with a connection, or closes it when the watch wants none.
    /// </summary>
    /// <returns>True when the watch waits with it.</returns>
    private async Task<bool> TryBeginAsync(WatchSession newSession)
    {
        bool isKept;
        lock (this.stateLock)
        {
            isKept = !this.isStopped && this.earlyBreaks < MAX_EARLY_BREAKS && this.session is null;
            if (isKept)
            {
                newSession.Waiting = Task.Run(() => this.WatchAsync(newSession));
                this.session = newSession;
            }
        }

        if (!isKept)
            await this.CloseAsync(newSession.Connector);

        return isKept;
    }

    /// <summary>
    /// Waits and compares until somebody takes the session, a run has to look at the mailbox, or the connection breaks.
    /// </summary>
    private async Task WatchAsync(WatchSession current)
    {
        try
        {
            await this.WaitAndCompareAsync(current);
            if (this.TryRemoveSession(current))
                await this.CloseAsync(current.Connector);
        }
        catch (Exception exception)
        {
            //
            // Should somebody be taking the session right now, they find out about the broken
            // connection themselves:
            //
            current.IsBroken = true;
            if (!this.TryRemoveSession(current))
                return;

            var reason = exception is MailboxConnectionException { Failure: var failure } ? failure.ToString() : exception.GetType().Name;
            var isTriedAgain = this.RecordBreak(current.Connector, reason);
            await this.CloseAsync(current.Connector);
            if (isTriedAgain)
                current.Callbacks.ReportConnectionLost(mailboxId);
        }
    }

    private async Task WaitAndCompareAsync(WatchSession current)
    {
        var stopToken = current.StopSource.Token;
        while (!stopToken.IsCancellationRequested)
        {
            //
            // The connection may last for days, and the organization may change its mind meanwhile:
            //
            if (!current.Callbacks.IsServerAllowed(current.Watched.Mailbox.Host))
            {
                logger.LogInformation("Closing the connection of mailbox '{MailboxId}', since the organization no longer allows its mail server.", mailboxId);
                return;
            }

            var isAnnounced = await current.Connector.WaitForChangesAsync(current.Watched.FolderPath, current.KnownState, timings.WaitDuration, stopToken);
            if (isAnnounced)
                await this.LetChangesGatherAsync(stopToken);

            if (stopToken.IsCancellationRequested)
                return;

            //
            // Without a baseline, or once a run is on its way, the waiting only keeps the connection
            // from falling asleep:
            //
            if (current.Watched.Baseline is not { } baseline || current.IsRunRequested)
                continue;

            var knownState = current.KnownState;
            if (await this.CompareAsync(current, baseline, stopToken) is not MailFolderComparison.CHANGED)
            {
                //
                // Announced, and yet nothing changed: perhaps the server tells something else about
                // the open folder than about the closed one. The next wait would end at once then.
                //
                if (isAnnounced && current.KnownState == knownState)
                    current.KnownState = null;

                continue;
            }

            current.KnownState = null;
            current.IsRunRequested = true;
            await this.RequestRunAsync(current);
        }
    }

    /// <summary>
    /// Waits a moment after an announcement, and longer when the last one was only just.
    /// </summary>
    private async Task LetChangesGatherAsync(CancellationToken stopToken)
    {
        // A clock which was set back must not put this off by more than the usual distance:
        var untilNextAnnouncement = this.nextAnnouncementUtc - DateTimeOffset.UtcNow;
        var pause = untilNextAnnouncement > timings.AnnouncementDistance ? timings.AnnouncementDistance : untilNextAnnouncement;
        if (pause < timings.GatheringTime)
            pause = timings.GatheringTime;

        await Task.Delay(pause, stopToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        this.nextAnnouncementUtc = DateTimeOffset.UtcNow + timings.AnnouncementDistance;
    }

    /// <summary>
    /// Compares the folders with what the last run left: all of them when it is their turn, the watched one otherwise.
    /// </summary>
    private async Task<MailFolderComparison> CompareAsync(WatchSession current, MailboxBaseline baseline, CancellationToken stopToken)
    {
        var startedUtc = DateTimeOffset.UtcNow;
        MailFolderComparison comparison;
        var comparesAllFolders = current.Connector.ListsFolderStates || this.IsTurnOfAllFolders(current, startedUtc);
        if (comparesAllFolders)
        {
            comparison = await CompareAllFoldersAsync(current, baseline, stopToken);
            if (stopToken.IsCancellationRequested)
                return comparison;

            current.ComparedUtc = startedUtc;
        }
        else
        {
            current.KnownState = await current.Connector.GetFolderStateAsync(current.Watched.FolderPath, CancellationToken.None);
            comparison = baseline.Compare(current.Watched.FolderPath, current.KnownState);
        }

        if (comparison is not MailFolderComparison.UNCHANGED)
        {
            // From now on, a sync at the interval has something to find out:
            this.SetUpToDate(current, null);
        }
        else if (comparesAllFolders)
        {
            this.SetUpToDate(current, startedUtc);
            current.Callbacks.ReportUpToDate(mailboxId, startedUtc);
        }

        return comparison;
    }

    private void SetUpToDate(WatchSession current, DateTimeOffset? upToDateUtc)
    {
        lock (this.stateLock)
            current.UpToDateUtc = upToDateUtc;
    }

    /// <summary>
    /// Whether the last comparison of all folders would be older than the sync interval after one more wait.
    /// </summary>
    private bool IsTurnOfAllFolders(WatchSession current, DateTimeOffset nowUtc)
    {
        var sinceLastComparison = nowUtc - current.ComparedUtc;
        return sinceLastComparison < TimeSpan.Zero || sinceLastComparison + timings.WaitDuration >= timings.SyncInterval;
    }

    private static async Task<MailFolderComparison> CompareAllFoldersAsync(WatchSession current, MailboxBaseline baseline, CancellationToken stopToken)
    {
        // As the run picked them which left the baseline. Other settings are a matter of the next run:
        var folders = baseline.Scope.SelectFolders(await current.Connector.GetFoldersAsync(true, CancellationToken.None)).Folders;

        // A folder which was deleted, renamed, or moved to the trash:
        if (baseline.Folders.Keys.Except(folders.Select(folder => folder.FullName), StringComparer.Ordinal).Any())
            return MailFolderComparison.CHANGED;

        var result = MailFolderComparison.UNCHANGED;
        foreach (var folder in folders)
        {
            // Never within a command, since that would cost the connection:
            if (stopToken.IsCancellationRequested)
                return MailFolderComparison.UNKNOWN;

            var state = folder.State ?? await current.Connector.GetFolderStateAsync(folder.FullName, CancellationToken.None);
            if (folder.FullName == current.Watched.FolderPath)
                current.KnownState = state;

            var comparison = baseline.Compare(folder.FullName, state);
            if (comparison is MailFolderComparison.CHANGED)
                return MailFolderComparison.CHANGED;

            if (comparison is not MailFolderComparison.UNCHANGED)
                result = comparison;
        }

        return result;
    }

    private async Task RequestRunAsync(WatchSession current)
    {
        try
        {
            await current.Callbacks.RequestRun(mailboxId, DataSourceEmbeddingRefreshMode.SERVER_NOTIFICATION);
        }
        catch (Exception exception)
        {
            // The next sync at the interval makes up for it, cf. IsUpToDate:
            logger.LogWarning(exception, "Could not queue mailbox '{MailboxId}' after something changed on its server.", mailboxId);
        }
    }

    /// <summary>
    /// Takes the session out of the watch, and waits until it leaves the connection alone.
    /// </summary>
    /// <returns>The session, or null when there was none.</returns>
    private async Task<WatchSession?> EndSessionAsync()
    {
        WatchSession? ended;
        lock (this.stateLock)
        {
            ended = this.session;
            this.session = null;
        }

        if (ended is null)
            return null;

        await ended.StopSource.CancelAsync();
        await ended.Waiting;
        return ended;
    }

    /// <summary>
    /// Takes a session out of the watch, unless somebody else did so before.
    /// </summary>
    private bool TryRemoveSession(WatchSession ended)
    {
        lock (this.stateLock)
        {
            if (this.session != ended)
                return false;

            this.session = null;
            return true;
        }
    }

    /// <summary>
    /// Counts a connection which broke, when it did not last for one sync interval.
    /// </summary>
    /// <returns>True when the watch goes on with the next connection, false when it gave up.</returns>
    private bool RecordBreak(ImapMailboxConnector connector, string reason)
    {
        var lifetime = DateTimeOffset.UtcNow - connector.SignedInAtUtc;
        bool hasGivenUp;
        lock (this.stateLock)
        {
            this.earlyBreaks = lifetime >= timings.SyncInterval ? 0 : this.earlyBreaks + 1;
            hasGivenUp = this.earlyBreaks >= MAX_EARLY_BREAKS;
        }

        logger.LogInformation("The connection to the server of mailbox '{MailboxId}' broke after {Minutes:F0} minute(s): {Reason}.", mailboxId, lifetime?.TotalMinutes ?? 0, reason);
        if (hasGivenUp)
            this.LogKind(MailboxWatchKind.GIVEN_UP);

        return !hasGivenUp;
    }

    private async Task CloseAsync(ImapMailboxConnector connector)
    {
        try
        {
            await connector.DisposeAsync();
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Could not close the connection of mailbox '{MailboxId}' properly.", mailboxId);
        }
    }

    /// <summary>
    /// Writes into the log how AI Studio learns about new mails, once that changes.
    /// </summary>
    private void LogKind(MailboxWatchKind kind)
    {
        lock (this.stateLock)
        {
            if (this.loggedKind == kind)
                return;

            this.loggedKind = kind;
        }

        var minutes = timings.SyncInterval.TotalMinutes;
        switch (kind)
        {
            case MailboxWatchKind.SERVER_ANNOUNCES:
                logger.LogInformation("The mail server of mailbox '{MailboxId}' announces changes in the inbox, or in the folder the mailbox is limited to, right away. AI Studio keeps one connection open for this, and compares the other folders at least every {Minutes} minutes.", mailboxId, minutes);
                break;

            case MailboxWatchKind.SERVER_IS_ASKED:
                logger.LogInformation("The mail server of mailbox '{MailboxId}' announces no changes. AI Studio keeps one connection open, asks every minute about the inbox, or about the folder the mailbox is limited to, and compares the other folders at least every {Minutes} minutes.", mailboxId, minutes);
                break;

            case MailboxWatchKind.ONLY_SYNCS:
                logger.LogInformation("The last sync of mailbox '{MailboxId}' left something undone, e.g., a mail which could not be embedded. Until a sync gets through everything, AI Studio looks for changes every {Minutes} minutes only.", mailboxId, minutes);
                break;

            case MailboxWatchKind.GIVEN_UP:
                logger.LogWarning("The connection to the server of mailbox '{MailboxId}' broke {Count} times in a row, and none lasted for {Minutes} minutes. Some networks end every connection after a while. AI Studio keeps none open anymore and looks for changes at this interval only. It tries again after a restart, or once somebody refreshes the mailbox or saves its settings.", mailboxId, MAX_EARLY_BREAKS, minutes);
                break;
        }
    }
}