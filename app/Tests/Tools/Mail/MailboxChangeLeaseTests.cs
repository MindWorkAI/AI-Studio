using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks that the index fits to the server before anybody else reads it, after AI Studio itself changed mails.
/// </summary>
/// <remarks>
/// A run which waits for the connection begins right after the change. Were the index behind then,
/// the run would take every moved mail for a deleted one, and with many of them, it would ask the user
/// whether to remove them all.
/// </remarks>
[TestFixture]
public sealed class MailboxChangeLeaseTests
{
    private const string CAPABILITIES = MailboxSync.CAPABILITIES + " MOVE UIDPLUS";

    [Test]
    public async Task AWaitingRunFindsEveryMovedMailAndEmbedsNothing()
    {
        const int MAIL_COUNT = 150;
        await using var sync = await MailboxSync.CreateAsync(CAPABILITIES);
        for (var number = 0; number < MAIL_COUNT; number++)
            sync.Inbox.Add($"mail {number}");

        await sync.RunAsync(DataSourceEmbeddingRefreshMode.HASH_CHECK);
        var run = Task.CompletedTask;
        var result = await sync.ChangeAsync(async lease =>
        {
            // It comes as far as the gate before it gives the thread back:
            run = sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);
            return await MoveAllToProjectsAsync(lease);
        });

        await run;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(new MailboxLeaseResult<int>(MailboxLeaseStatus.DONE, MAIL_COUNT + 2)));
            Assert.That(sync.LastStatus.State, Is.EqualTo(DataSourceEmbeddingState.COMPLETED));
            Assert.That(sync.LastStatus.Attention, Is.EqualTo(DataSourceAttention.NONE), "The guard against mass removals has nothing to hold back.");
            Assert.That(sync.EmbeddedTexts, Is.Empty);
            Assert.That(await sync.StoredMailCountAsync("INBOX"), Is.Zero);
            Assert.That(await sync.StoredMailCountAsync("Projekte"), Is.EqualTo(MAIL_COUNT + 3));
        }
    }

    [Test]
    public async Task TheWatchGoesOnAndTheChangeBringsASync()
    {
        await using var sync = await MailboxSync.CreateAsync(CAPABILITIES);
        sync.Track();
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.HASH_CHECK);
        await sync.WaitForIdleAsync();

        await sync.ChangeAsync(MoveAllToProjectsAsync);
        await ScriptedImapServer.WaitUntilAsync(() => !sync.RequestedRuns.IsEmpty, "the watch asks for a run");
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.SERVER_NOTIFICATION);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sync.SignIns, Is.EqualTo(1));
            Assert.That(sync.EmbeddedTexts, Is.Empty);
            Assert.That(await sync.StoredMailCountAsync("Projekte"), Is.EqualTo(3));
        }
    }

    [Test]
    public async Task ABackupWaitsForTheCurrentStepOnly()
    {
        await using var sync = await MailboxSync.CreateAsync(CAPABILITIES);
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.HASH_CHECK);
        var backup = Task.CompletedTask;
        var result = await sync.ChangeAsync(lease =>
        {
            var endsBefore = lease.ShouldEnd;
            sync.Pauses.Begin();
            backup = sync.Pauses.WaitForWritersAsync(CancellationToken.None);
            return Task.FromResult(!endsBefore && lease.ShouldEnd && !backup.IsCompleted);
        });

        await backup;
        var resultDuringBackup = await sync.ChangeAsync(_ => Task.FromResult(true), TimeSpan.FromMilliseconds(50));
        var waitingChange = sync.ChangeAsync(_ => Task.FromResult(true));
        sync.Pauses.End();
        var resultAfterBackup = await waitingChange;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(new MailboxLeaseResult<bool>(MailboxLeaseStatus.DONE, true)));
            Assert.That(resultDuringBackup.Status, Is.EqualTo(MailboxLeaseStatus.BUSY));
            Assert.That(resultAfterBackup.Value, Is.True);
        }
    }

    /// <remarks>
    /// The backup stopped the run already, so the change is the next one at the connection. It must not
    /// keep the backup waiting, nor write while the backup copies the index.
    /// </remarks>
    [Test]
    public async Task AChangeWhichWaitsForTheConnectionLeavesTheBackupAlone()
    {
        await using var sync = await MailboxSync.CreateAsync(CAPABILITIES);
        var hasChanged = false;
        var change = Task.CompletedTask;
        await sync.LeaseAsync(_ =>
        {
            change = sync.ChangeAsync(_ => Task.FromResult(hasChanged = true));
            sync.Pauses.Begin();
            return Task.FromResult(true);
        });

        await sync.Pauses.WaitForWritersAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));
        await Task.Delay(50);
        Assert.That(hasChanged, Is.False);

        sync.Pauses.End();
        await change;
        Assert.That(hasChanged, Is.True);
    }

    [Test]
    public async Task AChangeEndsOnceItsShareIsUsedUpOrTheUserStopsIt()
    {
        await using var sync = await MailboxSync.CreateAsync(CAPABILITIES, changeShare: TimeSpan.Zero);
        await using var patientSync = await MailboxSync.CreateAsync(CAPABILITIES);
        using var stopSource = new CancellationTokenSource();

        var shareIsUsedUp = await sync.ChangeAsync(lease => Task.FromResult(lease.ShouldEnd));
        var isStopped = await patientSync.ChangeAsync(async lease =>
        {
            var endsBefore = lease.ShouldEnd;
            await stopSource.CancelAsync();
            return !endsBefore && lease.ShouldEnd && !lease.CommandToken.IsCancellationRequested;
        }, stopToken: stopSource.Token);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(shareIsUsedUp.Value, Is.True);
            Assert.That(isStopped, Is.EqualTo(new MailboxLeaseResult<bool>(MailboxLeaseStatus.DONE, true)), "The work ends by itself and tells what it changed so far.");
        }
    }

    /// <remarks>
    /// The other mailbox has an index of its own, which the same change concerns. Were it synced meanwhile, the run
    /// would find a folder gone.
    /// </remarks>
    [Test]
    public async Task AChangeOfTheAccountKeepsTheOtherMailboxesWaiting()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        await mailbox.SyncAsync();
        await mailbox.AddOtherMailboxAsync();
        var run = Task.CompletedTask;
        var result = await mailbox.Sync.ChangeAccountAsync(async lease =>
        {
            run = mailbox.SyncOtherMailboxAsync();
            await Task.Delay(50);
            return !run.IsCompleted && lease.Account.OtherMailboxIds.SequenceEqual([ChangeableMailbox.OTHER_MAILBOX_ID]);
        });

        await run;
        Assert.That(result, Is.EqualTo(new MailboxLeaseResult<bool>(MailboxLeaseStatus.DONE, true)));
    }

    /// <remarks>
    /// Each of them needs the connection of the other mailbox. Without an order, each would hold its own and wait forever.
    /// </remarks>
    [Test]
    public async Task TwoChangesOfAnAccountComeOneAfterTheOther()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        await mailbox.AddOtherMailboxAsync();
        var otherMailbox = mailbox.Sync.Settings.ConfigurationData.Mailboxes.Single();
        mailbox.Sync.Settings.ConfigurationData.Mailboxes.Add(mailbox.Sync.Configured!.Value);
        var otherChange = Task.FromResult(new MailboxLeaseResult<bool>(MailboxLeaseStatus.BUSY));
        var change = await mailbox.Sync.ChangeAccountAsync(async _ =>
        {
            otherChange = mailbox.Sync.ChangeAccountAsync(lease => Task.FromResult(lease.Account.OtherMailboxIds.SequenceEqual([MailboxSync.MAILBOX_ID])), otherMailbox: otherMailbox);
            await Task.Delay(50);
            return !otherChange.IsCompleted;
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(change, Is.EqualTo(new MailboxLeaseResult<bool>(MailboxLeaseStatus.DONE, true)));
            Assert.That(await otherChange.WaitAsync(TimeSpan.FromSeconds(10)), Is.EqualTo(new MailboxLeaseResult<bool>(MailboxLeaseStatus.DONE, true)));
        }
    }

    /// <remarks>
    /// The change holds its own mailbox already and waits for the other one when the backup begins. It must neither keep
    /// the backup waiting nor hold any mailbox until the backup is over.
    /// </remarks>
    [Test]
    public async Task AChangeOfTheAccountLeavesTheBackupAlone()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        await mailbox.AddOtherMailboxAsync();
        mailbox.Sync.Inbox.Add("arrives later");
        var hasChanged = false;
        var change = Task.CompletedTask;
        await mailbox.Sync.RunAsync(DataSourceEmbeddingRefreshMode.HASH_CHECK, mailbox.Sync.Inbox, () =>
        {
            change = mailbox.Sync.ChangeAccountAsync(_ => Task.FromResult(hasChanged = true));
            mailbox.Sync.Pauses.Begin();
        }, mailbox.Sync.Settings.ConfigurationData.Mailboxes.Single());

        await mailbox.Sync.Pauses.WaitForWritersAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));
        var ownLease = await mailbox.Sync.LeaseAsync(_ => Task.FromResult(true), TimeSpan.FromSeconds(10));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ownLease.Status, Is.EqualTo(MailboxLeaseStatus.DONE));
            Assert.That(hasChanged, Is.False);
        }

        mailbox.Sync.Pauses.End();
        await change.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.That(hasChanged, Is.True);
    }

    [Test]
    public async Task AChangeOfTheAccountGivesUpAfterItsTime()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        await mailbox.AddOtherMailboxAsync();
        mailbox.Sync.Inbox.Add("arrives later");
        var change = Task.FromResult(new MailboxLeaseResult<bool>(MailboxLeaseStatus.DONE));
        await mailbox.Sync.RunAsync(DataSourceEmbeddingRefreshMode.HASH_CHECK, mailbox.Sync.Inbox, () =>
        {
            change = mailbox.Sync.ChangeAccountAsync(_ => Task.FromResult(true), TimeSpan.FromMilliseconds(50));
            change.Wait(TimeSpan.FromSeconds(10));
        }, mailbox.Sync.Settings.ConfigurationData.Mailboxes.Single());

        var nextChange = await mailbox.Sync.ChangeAccountAsync(_ => Task.FromResult(true), TimeSpan.FromSeconds(10));
        using (Assert.EnterMultipleScope())
        {
            Assert.That((await change).Status, Is.EqualTo(MailboxLeaseStatus.BUSY));
            Assert.That(nextChange.Status, Is.EqualTo(MailboxLeaseStatus.DONE), "Nothing is held any longer.");
        }
    }

    private static async Task<int> MoveAllToProjectsAsync(MailboxChangeLease lease)
    {
        await lease.Connector.OpenFolderForChangesAsync("INBOX", lease.CommandToken);
        var locations = await lease.IndexStore.GetMailLocationsAsync(lease.Mailbox.Id, "INBOX", CancellationToken.None);
        var moved = await lease.Connector.MoveMailsAsync(locations.Keys.ToList(), "Projekte", lease.CommandToken);
        await lease.IndexStore.MoveMailLocationsAsync(lease.Mailbox.Id, "INBOX", "Projekte", moved.NewUids, CancellationToken.None);
        return moved.NewUids.Count;
    }
}