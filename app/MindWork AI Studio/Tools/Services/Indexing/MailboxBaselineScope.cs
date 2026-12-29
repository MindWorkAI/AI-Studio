using AIStudio.Settings.DataModel;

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
internal sealed record MailboxBaselineScope(string EmbeddingSignature, string RootFolder, bool IncludeSentAndDrafts, MailboxMaxAge MaxAge)
{
    /// <summary>
    /// Reads the scope of a run from the settings of its mailbox.
    /// </summary>
    /// <param name="mailbox">The mailbox.</param>
    /// <param name="embeddingSignature">The embedding signature of the index the run works for.</param>
    /// <returns>The scope.</returns>
    public static MailboxBaselineScope Of(DataSourceMailbox mailbox, string embeddingSignature) => new(embeddingSignature, mailbox.RootFolder, mailbox.IncludeSentAndDrafts, mailbox.MaxAge);
}