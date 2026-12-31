using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks when a mail tool asks for drafts, and that only then a search starts a sync.
/// </summary>
/// <remarks>
/// A user who saved a draft a moment ago and asks the AI to improve it must not hear that there is
/// no such draft. A sync with every search would go too far, though.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class MailDraftSyncTests : ToolRegistryTestBase
{
    private static readonly DataSourceMailbox WORK = new() { Id = "5a1e7c3d-9b2f-4d8e-a6c4-3f0b9d2e1c75", Name = "Work" };

    private static readonly IReadOnlyList<MailFolderRecord> FOLDERS = [Folder("INBOX"), Folder("Entwürfe", MailFolderSpecialUse.DRAFTS), Folder("Gesendet", MailFolderSpecialUse.SENT)];

    [TestCase(true, MailSyncDecision.SYNC_REQUESTED)]
    [TestCase(false, MailSyncDecision.NOT_NEEDED)]
    public async Task OnlyASearchForDraftsStartsASync(bool asksForDrafts, MailSyncDecision expected)
    {
        this.ConfigureMailbox();
        using var service = this.CreateService();
        var conditions = new MailConditions(new MailFilter(), null, asksForDrafts ? MailFolderSpecialUse.DRAFTS : null);

        var decision = await MailDraftSync.RequestIfNeededAsync(service, this.SettingsManager, WORK, conditions, conditions.ForMailbox(FOLDERS), new(null, DateTimeOffset.UtcNow.AddHours(-1), null, null, null, FOLDERS));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(decision, Is.EqualTo(expected), "Received mails keep to the interval.");
            Assert.That(service.GetStatuses(), Has.Count.EqualTo(asksForDrafts ? 1 : 0));
        }
    }

    [Test]
    public void TheDraftsAreAskedForByTheSpecialFolderOrByTheirPath()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(AsksForDrafts(new MailConditions(new MailFilter(), null, MailFolderSpecialUse.DRAFTS), FOLDERS), Is.True);
            Assert.That(AsksForDrafts(new MailConditions(new MailFilter(), "entwürfe", null), FOLDERS), Is.True, "A model which took the path over from a result asks for the drafts as well.");
            Assert.That(AsksForDrafts(new MailConditions(new MailFilter(), null, MailFolderSpecialUse.SENT), FOLDERS), Is.False);
            Assert.That(AsksForDrafts(new MailConditions(new MailFilter(), "INBOX", null), FOLDERS), Is.False);
            Assert.That(AsksForDrafts(new MailConditions(new MailFilter { IsUnread = true }, null, null), FOLDERS), Is.False, "A search across all folders keeps to the interval.");
        }
    }

    [Test]
    public void AMailboxWithoutAFolderForDraftsMayGetOneWithTheNextSync() =>
        Assert.That(AsksForDrafts(new MailConditions(new MailFilter(), null, MailFolderSpecialUse.DRAFTS), [Folder("INBOX")]), Is.True, "Some servers create the folder only when the first draft is saved.");

    private static bool AsksForDrafts(MailConditions conditions, IReadOnlyList<MailFolderRecord> folders) => MailDraftSync.AsksForDrafts(conditions, conditions.ForMailbox(folders), folders);

    private static MailFolderRecord Folder(string path, MailFolderSpecialUse specialUse = MailFolderSpecialUse.NONE) => new(path, specialUse, 1, null, null, null, null, null);

    private void ConfigureMailbox()
    {
        this.SettingsManager.ConfigurationData.Mailboxes.Add(WORK);
        this.SettingsManager.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_RAG_2024);
        this.SettingsManager.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_MAILBOXES_2026);
    }

    // Queueing a run needs none of the services which carry it out:
    private DataSourceEmbeddingService CreateService() => new(this.SettingsManager, null!, null!, null!, null!, null!, NullLogger<DataSourceEmbeddingService>.Instance);
}