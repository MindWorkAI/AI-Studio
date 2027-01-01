using AIStudio.Settings.DataModel;
using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// Which mails a run of a mailbox worked with, and for which index.
/// </summary>
/// <remarks>
/// The server knows nothing about these settings. After one of them changed, every folder still stands
/// as it did, although other mails belong into the index now.
/// </remarks>
/// <param name="EmbeddingSignature">The embedding signature of the index, cf. DataSourceEmbeddingService.BuildEmbeddingSignature.</param>
/// <param name="RootFolder">The folder the mailbox is limited to, or empty for the whole mailbox.</param>
/// <param name="IncludeSentAndDrafts">Whether the folders for sent mails and for drafts count outside the root folder as well.</param>
/// <param name="MaxAge">How far back the index reaches.</param>
/// <param name="DeletionFolders">The folders which the mailboxes of the account chose for deleted mails, one per line. A single text, since two lists with the same folders would not count as equal.</param>
internal sealed record MailboxBaselineScope(string EmbeddingSignature, string RootFolder, bool IncludeSentAndDrafts, MailboxMaxAge MaxAge, string DeletionFolders)
{
    private const char SEPARATOR = '\n';

    /// <summary>
    /// Reads the scope of a run from the settings of its mailbox.
    /// </summary>
    /// <param name="mailbox">The mailbox.</param>
    /// <param name="account">The account of the mailbox.</param>
    /// <param name="embeddingSignature">The embedding signature of the index the run works for.</param>
    /// <returns>The scope.</returns>
    public static MailboxBaselineScope Of(DataSourceMailbox mailbox, MailAccount account, string embeddingSignature) =>
        new(embeddingSignature, mailbox.RootFolder, mailbox.IncludeSentAndDrafts, mailbox.MaxAge, string.Join(SEPARATOR, account.DeletionFolders));

    /// <summary>
    /// Picks the folders the run works through.
    /// </summary>
    /// <param name="serverFolders">The folders as the server lists them.</param>
    /// <returns>The selection.</returns>
    public MailFolderSelection SelectFolders(IReadOnlyList<MailServerFolder> serverFolders) =>
        MailFolderSelection.Select(serverFolders, this.RootFolder, this.IncludeSentAndDrafts, this.DeletionFolders.Split(SEPARATOR));
}