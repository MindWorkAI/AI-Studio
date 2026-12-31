using System.Text.Json.Nodes;

using AIStudio.Settings.DataModel;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks when a mail tool syncs a mailbox because the user may have changed something a moment ago.
/// </summary>
/// <remarks>
/// A user who just saved a draft or created a folder must not hear that there is no such thing. A
/// sync with every call would go too far, though, and a refused sign-in must never be tried again
/// on the way, or the account of the user gets locked.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class MailSyncOnDemandTests : ToolRegistryTestBase
{
    private static readonly DateTimeOffset NOW = new(2026, 10, 10, 9, 0, 0, TimeSpan.Zero);

    private static readonly DataSourceMailbox WORK = new() { Id = "5a1e7c3d-9b2f-4d8e-a6c4-3f0b9d2e1c75", Name = "Work" };

    [TestCase(true, 120, MailSyncDecision.SYNC_REQUESTED)]
    [TestCase(true, null, MailSyncDecision.SYNC_REQUESTED)]
    [TestCase(true, 30, MailSyncDecision.NOT_NEEDED)]
    [TestCase(false, 120, MailSyncDecision.AUTOMATIC_REFRESH_OFF)]
    [TestCase(false, 30, MailSyncDecision.NOT_NEEDED)]
    public void AMailboxIsSyncedOnlyWhenItsIndexMayBeOutdated(bool automaticRefresh, int? secondsSinceLastSync, MailSyncDecision expected)
    {
        var lastSync = secondsSinceLastSync is { } seconds ? NOW.AddSeconds(-seconds) : (DateTimeOffset?)null;

        Assert.That(MailSyncOnDemand.Decide(automaticRefresh, Coverage(lastSync, signInRefusedAtUtc: null), NOW), Is.EqualTo(expected), "A first sync which is still running gets a follow-up, since it may have looked at the folder before the change.");
    }

    [Test]
    public void ARefusedSignInIsNeverTriedOnTheWay() =>
        Assert.That(MailSyncOnDemand.Decide(true, Coverage(NOW.AddHours(-1), NOW.AddMinutes(-30)), NOW), Is.EqualTo(MailSyncDecision.NOT_NEEDED), "Every refused attempt brings the account of the user closer to being locked.");

    [TestCase(true)]
    [TestCase(false)]
    public void PausedUpdatesAreNotSyncedOnTheWay(bool automaticRefresh) =>
        Assert.That(MailSyncOnDemand.Decide(automaticRefresh, Coverage(NOW.AddHours(-1), signInRefusedAtUtc: null, updatesPausedSinceUtc: NOW.AddHours(-1)), NOW), Is.EqualTo(MailSyncDecision.NOT_NEEDED), "The user paused the updates on purpose, and the automatic refresh has nothing to do with it.");

    [Test]
    public void AModelLearnsOnceThatTheUpdatesArePaused()
    {
        var coverage = Coverage(NOW.AddHours(-1), signInRefusedAtUtc: null, updatesPausedSinceUtc: NOW.AddHours(-1));
        var description = new JsonObject();
        var issues = new JsonArray();

        MailToolResults.DescribeCoverage(description, issues, coverage, TimeZoneInfo.Utc);
        MailSyncOnDemand.Describe(description, issues, MailSyncOnDemand.Decide(false, coverage, NOW), "Something may be missing.", "Ask again.");

        var texts = issues.Select(issue => issue!.GetValue<string>()).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(texts, Has.Exactly(1).Contains("paused the updates"));
            Assert.That(texts, Has.None.Contains("switched off"), "Syncing by hand does nothing while the updates are paused.");
        }
    }

    [Test]
    public void TheResultSaysWhatMayBeMissingAndWhatHelps()
    {
        var requested = new JsonObject();
        var requestedIssues = new JsonArray();
        var switchedOff = new JsonObject();
        var switchedOffIssues = new JsonArray();

        MailSyncOnDemand.Describe(requested, requestedIssues, MailSyncDecision.SYNC_REQUESTED, "Something may be missing.", "Ask again.");
        MailSyncOnDemand.Describe(switchedOff, switchedOffIssues, MailSyncDecision.AUTOMATIC_REFRESH_OFF, "Something may be missing.", "Ask again.");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requested["sync_requested"]!.GetValue<bool>(), Is.True);
            Assert.That(requestedIssues.Single()!.GetValue<string>(), Is.EqualTo("Something may be missing. AI Studio started a sync to fetch them. Ask again."));
            Assert.That(switchedOff, Is.Empty);
            Assert.That(switchedOffIssues.Single()!.GetValue<string>(), Does.StartWith("Something may be missing. The user switched off").And.Not.Contain("Ask again."), "Asking again helps only once a sync ran.");
        }
    }

    [Test]
    public async Task APausedMailboxIsNotSynced()
    {
        this.SettingsManager.ConfigurationData.Mailboxes.Add(WORK with { UpdatesPausedSinceUtc = NOW });
        this.SettingsManager.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_RAG_2024);
        this.SettingsManager.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_MAILBOXES_2026);
        using var service = this.CreateService();

        Assert.That(await service.RequestMailboxSyncAsync(WORK.Id), Is.False);
    }

    [Test]
    public async Task ARequestedSyncIsQueued()
    {
        this.ConfigureMailbox();
        using var service = this.CreateService();

        var requested = await service.RequestMailboxSyncAsync(WORK.Id);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requested, Is.True);
            Assert.That(service.GetStatuses().Single(status => status.DataSourceId == WORK.Id).State, Is.EqualTo(DataSourceEmbeddingState.QUEUED));
        }
    }

    [Test]
    public async Task WithoutAutomaticRefreshNoSyncIsQueued()
    {
        this.ConfigureMailbox();
        this.SettingsManager.ConfigurationData.App.DataSourceIndexing.AutomaticRefresh = false;
        using var service = this.CreateService();

        var requested = await service.RequestMailboxSyncAsync(WORK.Id);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requested, Is.False, "Only the user starts a sync then.");
            Assert.That(service.GetStatuses(), Is.Empty);
        }
    }

    [Test]
    public async Task AMailboxWhichIsNotConfiguredIsNotSynced()
    {
        this.ConfigureMailbox();
        using var service = this.CreateService();

        Assert.That(await service.RequestMailboxSyncAsync("0e4b8d2a-6c1f-4a9e-b3d7-5f2c8e1a9b64"), Is.False);
    }

    private static MailboxCoverage Coverage(DateTimeOffset? lastCompleteSyncUtc, DateTimeOffset? signInRefusedAtUtc, DateTimeOffset? updatesPausedSinceUtc = null) => new(null, lastCompleteSyncUtc, signInRefusedAtUtc, updatesPausedSinceUtc, null, []);

    private void ConfigureMailbox()
    {
        this.SettingsManager.ConfigurationData.Mailboxes.Add(WORK);
        this.SettingsManager.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_RAG_2024);
        this.SettingsManager.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_MAILBOXES_2026);
    }

    // Queueing a run needs none of the services which carry it out:
    private DataSourceEmbeddingService CreateService() => new(this.SettingsManager, null!, null!, null!, null!, null!, NullLogger<DataSourceEmbeddingService>.Instance);
}