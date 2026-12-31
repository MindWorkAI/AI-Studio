using System.Text.Json.Nodes;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Services;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

/// <summary>
/// Starts a sync of a mailbox for a mail tool which asks for something the user may have changed a moment ago.
/// </summary>
/// <remarks>
/// AI Studio hears only about changes in the inbox right away, cf. MailboxWatch, and about those in
/// the other folders a few minutes later, or about a quarter of an hour with some mail servers. That
/// is too late for what the user just did in the mail program and now talks about: a draft, see
/// MailDraftSync, or a new folder, see ListMailFoldersTool. The tool does not wait for the sync,
/// which may take long. Its result says what may be missing until then.
/// </remarks>
internal static class MailSyncOnDemand
{
    /// <summary>
    /// How long after a complete sync the index counts as current.
    /// </summary>
    public static readonly TimeSpan CURRENT_FOR = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Decides what to do about changes since the last complete sync.
    /// </summary>
    /// <remarks>
    /// A refused sign-in is reported anyway, and a sync would not sign in. The same holds for updates
    /// which the user paused: no sync runs until the user resumes them. A first sync which is still
    /// running gets a follow-up, since it may have looked at the folder before the change.
    /// </remarks>
    /// <param name="automaticRefresh">Whether the user lets the data sources refresh on their own.</param>
    /// <param name="coverage">How far the index of the mailbox reaches.</param>
    /// <param name="now">The current point in time.</param>
    /// <returns>What to do.</returns>
    public static MailSyncDecision Decide(bool automaticRefresh, MailboxCoverage coverage, DateTimeOffset now)
    {
        if (coverage.SignInRefusedAtUtc is not null || coverage.UpdatesPausedSinceUtc is not null)
            return MailSyncDecision.NOT_NEEDED;

        if (coverage.LastCompleteSyncUtc is { } lastSync && now - lastSync < CURRENT_FOR)
            return MailSyncDecision.NOT_NEEDED;

        return automaticRefresh ? MailSyncDecision.SYNC_REQUESTED : MailSyncDecision.AUTOMATIC_REFRESH_OFF;
    }

    /// <summary>
    /// Requests a sync of a mailbox when its index may be outdated.
    /// </summary>
    /// <param name="embeddingService">The service which syncs the mailbox.</param>
    /// <param name="settingsManager">The settings, which say whether the data sources refresh on their own.</param>
    /// <param name="mailbox">The mailbox.</param>
    /// <param name="coverage">How far the index of the mailbox reaches.</param>
    /// <returns>What was done, for the result to tell the model. NOT_NEEDED as well when the service declined the sync after all.</returns>
    public static async Task<MailSyncDecision> RequestIfOutdatedAsync(DataSourceEmbeddingService embeddingService, SettingsManager settingsManager, DataSourceMailbox mailbox, MailboxCoverage coverage)
    {
        var decision = Decide(settingsManager.ConfigurationData.App.DataSourceIndexing.AutomaticRefresh, coverage, DateTimeOffset.UtcNow);
        if (decision is MailSyncDecision.SYNC_REQUESTED && !await embeddingService.RequestMailboxSyncAsync(mailbox.Id))
            return MailSyncDecision.NOT_NEEDED;

        return decision;
    }

    /// <summary>
    /// Adds what may be outdated to what the model learns about a mailbox, and to its issues.
    /// </summary>
    /// <param name="description">What the model learns about the mailbox.</param>
    /// <param name="issues">What kept the result from covering the whole mailbox.</param>
    /// <param name="decision">What was done about it.</param>
    /// <param name="whatIsOutdated">The sentence which names what may be missing or outdated.</param>
    /// <param name="whenMissing">The sentence which tells the model what to do when something the user expects is missing.</param>
    public static void Describe(JsonObject description, JsonArray issues, MailSyncDecision decision, string whatIsOutdated, string whenMissing)
    {
        switch (decision)
        {
            case MailSyncDecision.SYNC_REQUESTED:
                description["sync_requested"] = true;
                issues.Add($"{whatIsOutdated} AI Studio started a sync to fetch them. {whenMissing}");
                break;

            case MailSyncDecision.AUTOMATIC_REFRESH_OFF:
                issues.Add($"{whatIsOutdated} The user switched off that AI Studio refreshes its data sources on its own, so they appear only once the user syncs the mailbox in AI Studio, on the page of the background embeddings.");
                break;
        }
    }
}