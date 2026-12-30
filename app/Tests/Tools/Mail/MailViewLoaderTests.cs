using AIStudio.Tools.Mail;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks that the viewer finds a mail which is no longer where the index says, and gives up after one more try.
/// </summary>
/// <remarks>
/// Mails move all the time: the user archives them, a rule sorts them, another program deletes them.
/// </remarks>
[TestFixture]
public sealed class MailViewLoaderTests
{
    [Test]
    public async Task AMailWhereTheIndexSaysNeedsNoSync()
    {
        await using var sync = await CreateSyncedAsync();
        var access = new SyncedMailboxAccess(sync);
        var searches = 0;
        var result = await (await CreateLoaderAsync(sync, access, "offer")).LoadFromServerAsync(CountSearchAsync, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(MailSearchOutcome.FOUND));
            Assert.That(result.Value?.Body, Is.EqualTo("The text of offer."));
            Assert.That(access.Leases, Is.EqualTo(1));
            Assert.That(access.Syncs, Is.Zero);
            Assert.That(searches, Is.Zero);
            Assert.That(sync.SignIns, Is.EqualTo(1));
        }

        Task CountSearchAsync()
        {
            searches++;
            return Task.CompletedTask;
        }
    }

    [Test]
    public async Task AMailWhichMovedIsFoundAfterOneSync()
    {
        await using var sync = await CreateSyncedAsync();
        var access = new SyncedMailboxAccess(sync);
        var loader = await CreateLoaderAsync(sync, access, "offer");
        sync.Inbox.Remove("offer");
        sync.Projects.Add("offer");

        var result = await loader.LoadFromServerAsync(() => Task.CompletedTask, CancellationToken.None);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(MailSearchOutcome.FOUND));
            Assert.That(result.Value?.Subject, Is.EqualTo("offer"));
            Assert.That(access.Syncs, Is.EqualTo(1));
            Assert.That(sync.SignIns, Is.EqualTo(1), "The sync and both leases share one connection.");
            Assert.That(sync.EmbeddedTexts, Is.Empty, "A mail which moved is not embedded again.");
        }
    }

    [Test]
    public async Task ADeletedMailIsSearchedForOnlyOnce()
    {
        await using var sync = await CreateSyncedAsync();
        var access = new SyncedMailboxAccess(sync);
        var loader = await CreateLoaderAsync(sync, access, "offer");
        sync.Inbox.Remove("offer");

        var result = await loader.LoadFromServerAsync(() => Task.CompletedTask, CancellationToken.None);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(MailSearchOutcome.NOT_FOUND));
            Assert.That(result.Value, Is.Null);
            Assert.That(access.Syncs, Is.EqualTo(1));
            Assert.That((await loader.LoadFromIndexAsync(CancellationToken.None))?.Subject, Is.EqualTo("offer"), "The index still has the mail for a while.");
        }
    }

    /// <remarks>
    /// The server numbered the folder anew, and another mail got the number the index knows.
    /// </remarks>
    [Test]
    public async Task AFolderWhichWasNumberedAnewShowsNoOtherMail()
    {
        await using var sync = await CreateSyncedAsync();
        var access = new SyncedMailboxAccess(sync);
        var loader = await CreateLoaderAsync(sync, access, "schedule");
        sync.Mailbox.DeleteFolder(sync.Projects);
        var newFolder = sync.Mailbox.AddFolder("Projekte");
        newFolder.UidValidity = sync.Projects.UidValidity + 1;
        newFolder.Add("invitation");
        newFolder.Add("schedule");

        var result = await loader.LoadFromServerAsync(() => Task.CompletedTask, CancellationToken.None);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(MailSearchOutcome.FOUND));
            Assert.That(result.Value?.Subject, Is.EqualTo("schedule"));
            Assert.That(access.Syncs, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task ADeletedFolderEndsInTheVersionOfTheIndex()
    {
        await using var sync = await CreateSyncedAsync();
        var access = new SyncedMailboxAccess(sync);
        var loader = await CreateLoaderAsync(sync, access, "schedule");
        sync.Mailbox.DeleteFolder(sync.Projects);

        var result = await loader.LoadFromServerAsync(() => Task.CompletedTask, CancellationToken.None);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(MailSearchOutcome.NOT_FOUND));
            Assert.That(result.LeaseStatus, Is.EqualTo(MailboxLeaseStatus.DONE), "The server was there all the time.");
        }
    }

    [Test]
    public async Task APausedMailboxIsReadButNeverSynced([Values] bool hasMoved)
    {
        await using var sync = await CreateSyncedAsync();
        var access = new SyncedMailboxAccess(sync) { AllowsSync = false };
        var loader = await CreateLoaderAsync(sync, access, "offer");
        sync.Pause();
        if (hasMoved)
        {
            sync.Inbox.Remove("offer");
            sync.Projects.Add("offer");
        }

        var result = await loader.LoadFromServerAsync(() => Task.CompletedTask, CancellationToken.None);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(hasMoved ? MailSearchOutcome.NOT_FOUND_WITHOUT_SYNC : MailSearchOutcome.FOUND));
            Assert.That(access.Leases, Is.EqualTo(1));
            Assert.That(access.Syncs, Is.Zero);
            Assert.That(sync.SignIns, Is.EqualTo(2), "Nothing holds a connection while the updates are paused.");
        }
    }

    [Test]
    public async Task AServerNobodyReachesIsNoReasonToSearch([Values(MailboxLeaseStatus.SIGN_IN_REFUSED, MailboxLeaseStatus.SERVER_NOT_ALLOWED, MailboxLeaseStatus.CONNECTION_FAILED)] MailboxLeaseStatus refusal)
    {
        await using var sync = await CreateSyncedAsync();
        var access = new SyncedMailboxAccess(sync) { Refusal = refusal };
        var result = await (await CreateLoaderAsync(sync, access, "offer")).LoadFromServerAsync(() => Task.CompletedTask, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(MailSearchOutcome.NOT_SEARCHED));
            Assert.That(result.LeaseStatus, Is.EqualTo(refusal));
            Assert.That(access.Leases, Is.EqualTo(1));
            Assert.That(access.Syncs, Is.Zero);
        }
    }

    [Test]
    public async Task AMailTheIndexForgotIsNotThere()
    {
        await using var sync = await CreateSyncedAsync();
        var loader = new MailViewLoader(new SyncedMailboxAccess(sync), sync.Store.Client, MailboxSync.MAILBOX_ID, "unknown");
        Assert.That(await loader.LoadFromIndexAsync(CancellationToken.None), Is.Null);
    }

    private static async Task<MailboxSync> CreateSyncedAsync()
    {
        var sync = await MailboxSync.CreateAsync();
        sync.Track();
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.HASH_CHECK);
        await sync.WaitForIdleAsync();
        return sync;
    }

    private static async Task<MailViewLoader> CreateLoaderAsync(MailboxSync sync, IMailboxAccess access, string subject) =>
        new(access, sync.Store.Client, MailboxSync.MAILBOX_ID, (await sync.GetStoredMailAsync(subject)).MailId);
}