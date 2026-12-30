using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks that somebody outside a sync works with the connection the mailbox has already, and leaves everything as it was.
/// </summary>
/// <remarks>
/// Every further connection means another sign-in, and every sign-in the server refuses brings the
/// account closer to being locked. A connection which does not come back costs the next sync one.
/// </remarks>
[TestFixture]
public sealed class MailboxLeaseTests
{
    [Test]
    public async Task ABorrowedConnectionComesBackWithoutANewSyncOrSignIn()
    {
        await using var sync = await CreateTrackedAsync();
        var result = await sync.LeaseAsync(lease => lease.Connector.OpenFolderAsync("Projekte", lease.CommandToken));
        await sync.WaitForIdleAsync();
        await sync.AskForARoundAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(MailboxLeaseStatus.DONE));
            Assert.That(result.Value?.MessageCount, Is.EqualTo(1));
            Assert.That(sync.SignIns, Is.EqualTo(1));
            Assert.That(sync.Server.IsClosed, Is.False);
            Assert.That(sync.RequestedRuns, Is.Empty, "The watch still knows that nothing changed.");
        }
    }

    [Test]
    public async Task AMailWhichArrivesDuringALeaseIsNoticedAfterward()
    {
        await using var sync = await CreateTrackedAsync();
        await sync.LeaseAsync(async lease =>
        {
            sync.Inbox.Add("invitation", string.Empty);
            return await lease.Connector.OpenFolderAsync("Projekte", lease.CommandToken);
        });

        await ScriptedImapServer.WaitUntilAsync(() => !sync.RequestedRuns.IsEmpty, "the watch asks for a run");
        Assert.That(sync.RequestedRuns, Is.EqualTo(new[] { DataSourceEmbeddingRefreshMode.SERVER_NOTIFICATION }));
    }

    /// <remarks>
    /// Even a run which signs in anew waits, e.g., after the user asked for one: a mailbox has one connection.
    /// </remarks>
    [Test]
    public async Task ARunWaitsForTheLease([Values] bool signsInAnew)
    {
        await using var sync = await CreateTrackedAsync();
        var firstServer = sync.Server;
        var run = Task.CompletedTask;
        var result = await sync.LeaseAsync(async lease =>
        {
            // It comes as far as the gate before it gives the thread back:
            run = sync.RunAsync(signsInAnew ? DataSourceEmbeddingRefreshMode.HASH_CHECK : DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);
            for (var i = 0; i < 20; i++)
                await lease.Connector.OpenFolderAsync("Projekte", lease.CommandToken);

            return !run.IsCompleted && sync.SignIns is 1 && !firstServer.IsClosed;
        });

        await run;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Value, Is.True, "The run waits, and leaves the connection alone.");
            Assert.That(sync.SignIns, Is.EqualTo(signsInAnew ? 2 : 1));
            Assert.That(sync.LastStatus.State, Is.EqualTo(DataSourceEmbeddingState.COMPLETED));
        }
    }

    /// <remarks>
    /// A mailbox whose updates are paused, or any mailbox while nothing refreshes on its own.
    /// </remarks>
    [Test]
    public async Task WithoutAWatchEveryLeaseSignsInOnceAndClosesTheConnection()
    {
        await using var sync = await MailboxSync.CreateAsync();
        var firstResult = await sync.LeaseAsync(lease => lease.Connector.OpenFolderAsync("INBOX", lease.CommandToken));
        var firstServer = sync.Server;
        var secondResult = await sync.LeaseAsync(lease => lease.Connector.OpenFolderAsync("INBOX", lease.CommandToken));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(firstResult.Status, Is.EqualTo(MailboxLeaseStatus.DONE));
            Assert.That(secondResult.Status, Is.EqualTo(MailboxLeaseStatus.DONE));
            Assert.That(sync.SignIns, Is.EqualTo(2));
            Assert.That(firstServer.IsClosed, Is.True);
            Assert.That(sync.Server.IsClosed, Is.True);
        }
    }

    [Test]
    public async Task ARefusedSignInOnRecordKeepsTheLeaseFromSigningIn()
    {
        await using var sync = await MailboxSync.CreateAsync();
        await sync.Store.Client.UpsertMailboxAuthFailureAsync(MailboxSync.MAILBOX_ID, new MailboxAuthFailure(DateTimeOffset.UtcNow, "Kennwort abgelehnt"), CancellationToken.None);

        // This one signs in for real, which the test would notice at the status:
        var result = await sync.Indexer.LeaseAsync(sync.Store.Client, MailboxSync.MAILBOX_ID, () => sync.Configured, Timeout.InfiniteTimeSpan, MustNotBeCalled, CancellationToken.None);
        Assert.That(result.Status, Is.EqualTo(MailboxLeaseStatus.SIGN_IN_REFUSED));
    }

    [Test]
    public async Task AServerTheOrganizationDoesNotAllowIsNotAsked()
    {
        await using var sync = await CreateTrackedAsync();
        sync.Server.ForgetCommands();
        sync.Settings.ConfigurationData.MailboxSettings.AllowOnlyOrganizationMailServers = true;
        var result = await sync.LeaseAsync(MustNotBeCalled);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(MailboxLeaseStatus.SERVER_NOT_ALLOWED));
            Assert.That(sync.SignIns, Is.EqualTo(1));
            Assert.That(sync.Server.Commands, Is.Empty);
        }
    }

    [Test]
    public async Task WhoDoesNotWantToWaitHearsThatTheConnectionIsInUse()
    {
        await using var sync = await CreateTrackedAsync();
        var firstResult = await sync.LeaseAsync(_ => sync.LeaseAsync(MustNotBeCalled, TimeSpan.Zero));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(firstResult.Value?.Status, Is.EqualTo(MailboxLeaseStatus.BUSY));
            Assert.That(sync.SignIns, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task ALeaseWhichTakesTooLongLosesTheConnection()
    {
        await using var sync = await CreateTrackedAsync(TimeSpan.FromMilliseconds(50));
        var result = await sync.LeaseAsync(async lease =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, lease.CommandToken);
            return true;
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(MailboxLeaseStatus.TIMED_OUT));
            Assert.That(sync.Server.IsClosed, Is.True);
            Assert.That(IsRetryPlanned(sync), Is.True, "Otherwise, new mails would come only with the next sync at the interval.");
        }
    }

    [Test]
    public async Task AConnectionWhichBreaksIsReportedAndReplaced()
    {
        await using var sync = await CreateTrackedAsync();
        var result = await sync.LeaseAsync(async lease =>
        {
            sync.Server.Break();
            return await lease.Connector.OpenFolderAsync("INBOX", lease.CommandToken);
        });

        var brokenServer = sync.Server;
        var nextResult = await sync.LeaseAsync(lease => lease.Connector.OpenFolderAsync("INBOX", lease.CommandToken));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(MailboxLeaseStatus.CONNECTION_FAILED));
            Assert.That(result.Failure, Is.Not.Null);
            Assert.That(brokenServer.IsClosed, Is.True);
            Assert.That(IsRetryPlanned(sync), Is.True);
            Assert.That(nextResult.Status, Is.EqualTo(MailboxLeaseStatus.DONE));
            Assert.That(sync.SignIns, Is.EqualTo(2));
        }
    }

    /// <remarks>
    /// Without a run which follows, the mailbox would stay without a watch until the next sync at the interval.
    /// </remarks>
    [Test]
    public async Task AHeldConnectionWhichIsDeadMakesTheLeaseSignInAndARunFollow()
    {
        await using var sync = await CreateTrackedAsync();
        var deadServer = sync.Server;
        deadServer.Answer("NOOP", "NO Not now");
        var result = await sync.LeaseAsync(lease => lease.Connector.OpenFolderAsync("INBOX", lease.CommandToken));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(MailboxLeaseStatus.DONE));
            Assert.That(sync.SignIns, Is.EqualTo(2));
            Assert.That(deadServer.IsClosed, Is.True);
            Assert.That(sync.Server.IsClosed, Is.True);
            Assert.That(IsRetryPlanned(sync), Is.True);
        }
    }

    /// <remarks>
    /// A command which is cut off costs the connection, and whoever opens and closes one mail after
    /// the other would sign in each time.
    /// </remarks>
    [Test]
    public async Task WhoLosesInterestGivesTheConnectionBackAfterTheCommand()
    {
        await using var sync = await CreateTrackedAsync();
        var stopSource = new CancellationTokenSource();
        MailFolderState? stateAfterStop = null;
        var leaseTask = sync.LeaseAsync(async lease =>
        {
            await stopSource.CancelAsync();
            stateAfterStop = await lease.Connector.OpenFolderAsync("INBOX", lease.CommandToken);
            lease.ThrowIfStopped();
            return true;
        }, stopToken: stopSource.Token);

        await Assert.ThatAsync(() => leaseTask, Throws.InstanceOf<OperationCanceledException>());
        await sync.WaitForIdleAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(stateAfterStop, Is.Not.Null);
            Assert.That(sync.Server.IsClosed, Is.False);
            Assert.That(sync.SignIns, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task WhoLosesInterestWhileWaitingLeavesTheQueue()
    {
        await using var sync = await CreateTrackedAsync();
        var stopSource = new CancellationTokenSource();
        await sync.LeaseAsync(async _ =>
        {
            var waiting = sync.LeaseAsync(MustNotBeCalled, stopToken: stopSource.Token);
            await stopSource.CancelAsync();
            await Assert.ThatAsync(() => waiting, Throws.InstanceOf<OperationCanceledException>());
            return true;
        });

        var nextResult = await sync.LeaseAsync(_ => Task.FromResult(true), TimeSpan.Zero);
        Assert.That(nextResult.Status, Is.EqualTo(MailboxLeaseStatus.DONE), "Nobody holds the connection anymore.");
    }

    [Test]
    public async Task DeletingTheMailboxEndsTheLease()
    {
        await using var sync = await CreateTrackedAsync();
        var result = await sync.LeaseAsync(async lease =>
        {
            sync.Configured = null;
            sync.Indexer.StopTracking(MailboxSync.MAILBOX_ID);
            await Task.Delay(Timeout.InfiniteTimeSpan, lease.CommandToken);
            return true;
        });

        var nextResult = await sync.LeaseAsync(MustNotBeCalled);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(MailboxLeaseStatus.NOT_AVAILABLE));
            Assert.That(nextResult.Status, Is.EqualTo(MailboxLeaseStatus.NOT_AVAILABLE));
            Assert.That(sync.Server.IsClosed, Is.True);
            Assert.That(sync.SignIns, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task PausingTheUpdatesLetsTheLeaseFinish()
    {
        await using var sync = await CreateTrackedAsync();
        var result = await sync.LeaseAsync(async lease =>
        {
            sync.Pause();
            return await lease.Connector.OpenFolderAsync("INBOX", lease.CommandToken);
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(MailboxLeaseStatus.DONE));
            Assert.That(sync.Server.IsClosed, Is.True, "Nobody waits for changes anymore.");
        }
    }

    /// <summary>
    /// A mailbox which was synced once, and whose watch waits with the connection.
    /// </summary>
    private static async Task<MailboxSync> CreateTrackedAsync(TimeSpan? leaseLimit = null)
    {
        var sync = await MailboxSync.CreateAsync(leaseLimit: leaseLimit);
        sync.Track();
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);
        await sync.WaitForIdleAsync();
        return sync;
    }

    private static bool IsRetryPlanned(MailboxSync sync) => sync.Log.Entries.Any(entry => entry.Message.Contains("was out of reach. It is tried again in", StringComparison.Ordinal));

    private static Task<bool> MustNotBeCalled(MailboxLease lease) => throw new AssertionException("Nobody may get the connection.");
}