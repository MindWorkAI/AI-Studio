namespace AIStudio.Tools.Databases.IndexStore;

/// <summary>
/// Where a mail lies on the server, and whatever else decides whether it belongs into the index there.
/// </summary>
/// <param name="MailId">The id of the mail.</param>
/// <param name="ReceivedAtUtc">When the mail arrived at the server. In most folders, the index reaches back only so far, cf. MailFolderSelection.GetReceivedSince.</param>
/// <param name="Locations">Every place where the mail lies, ordered by folder and UID.</param>
public sealed record MailPlaces(string MailId, DateTimeOffset ReceivedAtUtc, IReadOnlyList<MailLocationRecord> Locations);