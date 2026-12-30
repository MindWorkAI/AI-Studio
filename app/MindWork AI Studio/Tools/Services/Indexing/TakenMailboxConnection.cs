using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// A connection somebody took out of a MailboxWatch, together with what the watch knew by then.
/// </summary>
/// <param name="Connector">The connection, which belongs to whoever took it.</param>
/// <param name="Watched">What the last run left to the watch.</param>
/// <param name="UpToDateUtc">When all folders were last asked about and stood as the last run left them, or null once one of them did not.</param>
/// <param name="ComparedUtc">When all folders were last asked about, whatever came of it.</param>
/// <param name="KnownState">How the watched folder stood when the server was asked last, or null when that says nothing.</param>
/// <param name="IsRunRequested">Whether the watch asked for a run which did not come yet.</param>
internal sealed record TakenMailboxConnection(ImapMailboxConnector Connector, WatchedMailbox Watched, DateTimeOffset? UpToDateUtc, DateTimeOffset ComparedUtc, MailFolderState? KnownState, bool IsRunRequested);