using System.Text.Json.Nodes;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

/// <summary>
/// Keeps the drafts which a mail tool reads up to date.
/// </summary>
/// <remarks>
/// A user who saved a draft a moment ago and asks the AI to improve it expects the AI to find it. A
/// tool which asks for drafts therefore starts a sync, unless the last one is just as recent, and
/// its result says that drafts may be missing or outdated until then, see MailSyncOnDemand. Received
/// mails need none of this: most of them arrive in the inbox, where AI Studio hears about them right
/// away, and nobody waits for a mail they are writing themselves there.
/// </remarks>
internal static class MailDraftSync
{
    /// <summary>
    /// Whether the conditions ask for drafts: by the special folder, or by the path of a folder the server marks for drafts.
    /// </summary>
    /// <remarks>
    /// Asking by the special folder counts even when the mailbox has no folder for drafts in the
    /// index yet: a server may create it only when the first draft is saved.
    /// </remarks>
    /// <param name="conditions">The conditions the model set.</param>
    /// <param name="filter">The conditions for the mailbox, with the folder turned into its paths.</param>
    /// <param name="folders">The folders of the mailbox.</param>
    public static bool AsksForDrafts(MailConditions conditions, MailFilter filter, IReadOnlyList<MailFolderRecord> folders) =>
        conditions.SpecialFolder is MailFolderSpecialUse.DRAFTS
        || (filter.FolderPaths is { } folderPaths && folders.Any(folder => folder.SpecialUse is MailFolderSpecialUse.DRAFTS && folderPaths.Contains(folder.Path, StringComparer.Ordinal)));

    /// <summary>
    /// Requests a sync of a mailbox when the conditions ask for its drafts and they may be outdated.
    /// </summary>
    /// <param name="embeddingService">The service which syncs the mailbox.</param>
    /// <param name="settingsManager">The settings, which say whether the data sources refresh on their own.</param>
    /// <param name="mailbox">The mailbox.</param>
    /// <param name="conditions">The conditions the model set.</param>
    /// <param name="filter">The conditions for the mailbox, with the folder turned into its paths.</param>
    /// <param name="coverage">How far the index of the mailbox reaches.</param>
    /// <returns>What was done, for the result to tell the model. NOT_NEEDED as well when the service declined the sync after all.</returns>
    public static async Task<MailSyncDecision> RequestIfNeededAsync(DataSourceEmbeddingService embeddingService, SettingsManager settingsManager, DataSourceMailbox mailbox, MailConditions conditions, MailFilter filter, MailboxCoverage coverage) =>
        AsksForDrafts(conditions, filter, coverage.Folders) ? await MailSyncOnDemand.RequestIfOutdatedAsync(embeddingService, settingsManager, mailbox, coverage) : MailSyncDecision.NOT_NEEDED;

    /// <summary>
    /// Adds what the model has to know about the drafts of a mailbox to what it learns about the mailbox, and to its issues.
    /// </summary>
    /// <param name="description">What the model learns about the mailbox.</param>
    /// <param name="issues">What kept the result from covering the whole mailbox.</param>
    /// <param name="decision">What was done about the drafts.</param>
    public static void Describe(JsonObject description, JsonArray issues, MailSyncDecision decision) => MailSyncOnDemand.Describe(
        description,
        issues,
        decision,
        "Drafts saved or changed since the last complete sync of this mailbox may be missing or outdated in this result.",
        "When a draft the user expects is missing, search again later, or tell the user to ask again shortly.");
}