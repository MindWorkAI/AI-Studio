using AIStudio.Provider;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

/// <summary>
/// The tools which read the mailboxes of the user: Search Mails, Read Mail, and Count Mails.
/// </summary>
/// <remarks>
/// All three see the same mails, so they need the same trust, and searching without reading or
/// counting would only get in the way. Each mailbox states the confidence it needs, and only a
/// provider which meets it may read the mailbox, see MailboxRetrievalService.GetReadableMailboxes.
/// The minimum of the collection applies to all mailboxes in addition.
/// </remarks>
public sealed class MailboxToolCollection : IToolCollection
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MailboxToolCollection).Namespace, nameof(MailboxToolCollection));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(MailboxToolCollection).Namespace, nameof(MailboxToolCollection));

    public ToolCollectionDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.MAILBOXES_COLLECTION_ID,
        ToolIds = [ToolSelectionRules.SEARCH_MAILS_TOOL_ID, ToolSelectionRules.READ_MAIL_TOOL_ID, ToolSelectionRules.COUNT_MAILS_TOOL_ID],

        //
        // Mails are highly confidential, and a mailbox whose own level was chosen too low should not be all that
        // protects them. Hence the level which the default scheme gives every cloud provider, as for the files of the
        // user, see FilesToolCollection: a scheme which trusts a provider less keeps all mailboxes from it.
        //
        MinimumProviderConfidence = ConfidenceLevel.MEDIUM,
        DescriptionForLLM = "Search, read, and count the mails in the mailboxes of the user, including their attachments. These tools only read: they work with a local index of the mailboxes, and change nothing in them.",
    };

    public string Icon => AppIcons.MAILBOX;

    public string GetDisplayName() => TB("Mailboxes");

    public string GetDescription() => TA("Lets the AI search, read, and count the mails in your mailboxes, including their attachments.");
}