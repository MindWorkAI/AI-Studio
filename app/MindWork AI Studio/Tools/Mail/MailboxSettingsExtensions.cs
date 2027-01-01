using AIStudio.Settings;
using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.Mail;

/// <summary>
/// Answers from the settings which mailboxes there are.
/// </summary>
public static class MailboxSettingsExtensions
{
    /// <param name="settingsManager">The settings.</param>
    extension(SettingsManager settingsManager)
    {
        /// <summary>
        /// Whether mailboxes exist in this installation right now: both of their previews are switched on.
        /// </summary>
        /// <remarks>
        /// Mailboxes are a preview of their own, on top of local RAG.
        /// </remarks>
        public bool AreMailboxesEnabled => PreviewFeatures.PRE_RAG_2024.IsEnabled(settingsManager) && PreviewFeatures.PRE_MAILBOXES_2026.IsEnabled(settingsManager);

        /// <summary>
        /// Whether a mailbox is there right now, so that AI Studio can show its mails.
        /// </summary>
        /// <remarks>
        /// A chat keeps the mails it names as sources, even after the user deleted their mailbox.
        /// </remarks>
        /// <param name="mailboxId">The id of the mailbox.</param>
        public bool HasMailbox(string mailboxId) => settingsManager.AreMailboxesEnabled && settingsManager.ConfigurationData.Mailboxes.Any(mailbox => mailbox.Id == mailboxId);

        /// <summary>
        /// Finds out what the settings say right now about the account of a mailbox, which other mailboxes may share.
        /// </summary>
        /// <param name="mailbox">The mailbox.</param>
        public MailAccount GetMailAccount(DataSourceMailbox mailbox) => MailAccount.Of(mailbox, settingsManager.ConfigurationData.Mailboxes);
    }
}