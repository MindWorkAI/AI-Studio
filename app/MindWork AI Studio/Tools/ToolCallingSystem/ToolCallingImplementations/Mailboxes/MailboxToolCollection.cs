using AIStudio.Provider;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

/// <summary>
/// The tools which read the mailboxes of the user: Search Mails, Read Mail, Check Mail for Warning Signs, Count Mails, and
/// List Mail Folders.
/// </summary>
/// <remarks>
/// All of them see the same mailboxes, so they need the same trust, and searching without reading,
/// counting, or knowing the folders would only get in the way. Each mailbox states the confidence it needs, and only a
/// provider which meets it may read the mailbox, see MailboxRetrievalService.GetReadableMailboxes.
/// A provider below the lowest level a mailbox may ask for cannot read any mailbox, which is why
/// the collection asks for that level.
/// </remarks>
public sealed class MailboxToolCollection : IToolCollection
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MailboxToolCollection).Namespace, nameof(MailboxToolCollection));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(MailboxToolCollection).Namespace, nameof(MailboxToolCollection));

    public ToolCollectionDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.MAILBOXES_COLLECTION_ID,
        ToolIds = [ToolSelectionRules.SEARCH_MAILS_TOOL_ID, ToolSelectionRules.READ_MAIL_TOOL_ID, ToolSelectionRules.CHECK_MAIL_TRUST_TOOL_ID, ToolSelectionRules.COUNT_MAILS_TOOL_ID, ToolSelectionRules.LIST_MAIL_FOLDERS_TOOL_ID],
        MinimumProviderConfidence = ConfidenceLevel.VERY_LOW,
        DescriptionForLLM = "Search, read, and count the mails in the mailboxes of the user, including their attachments, check whether a mail shows warning signs of a fraud, and find the folders the mails lie in. These tools only read: they work with a local index of the mailboxes, and change nothing in them.",
    };

    public string Icon => AppIcons.MAILBOX;

    public string GetDisplayName() => TB("Mailboxes");

    public string GetDescription() => TA("Lets the AI search, read, and count the mails in your mailboxes, including their attachments, check mails for warning signs of a fraud, and find your mail folders.");

    // The level of the collection is only the lowest a mailbox may ask for, see the remarks above:
    public PerSourceConfidence GetPerSourceConfidence() => new(
        TB("Per mailbox"),
        TB("Each mailbox sets in its settings which confidence level the provider of the chat and the embedding provider need to read it. Without a level, nobody reads it. A level chosen here applies to all mailboxes in addition; the higher one counts."));
}