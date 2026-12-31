using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Databases.ProvenanceStore;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// A batch which was noted, and possibly sent to the server, while nobody has looked yet what became of its mails.
/// </summary>
/// <param name="Batch">The batch as it was noted.</param>
/// <param name="Items">The mails of the batch.</param>
/// <param name="FlagsBefore">The flags of the mails before the change, by their UIDs.</param>
internal sealed record UnsettledMailChange(MailChangeBatch Batch, IReadOnlyList<MailChangeItem> Items, IReadOnlyDictionary<long, MailFlags> FlagsBefore);