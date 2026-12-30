using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// How often a MailboxWatch looks at its mailbox. Only tests use other times than the default ones.
/// </summary>
/// <param name="SyncInterval">The time between two syncs at the interval. Within this time, all folders are compared at least once, whatever the server can do.</param>
internal sealed record MailboxWatchTimings(TimeSpan SyncInterval)
{
    /// <summary>
    /// How long to wait for an announcement at a stretch, before the folders are compared anyway.
    /// </summary>
    public TimeSpan WaitDuration { get; init; } = ImapMailboxConnector.LONGEST_WAIT;

    /// <summary>
    /// How long to let further changes arrive after the first one, so that one sync finds all of them.
    /// </summary>
    public TimeSpan GatheringTime { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The shortest time between two announcements which AI Studio looks into. A mailing list may bring a mail every few seconds.
    /// </summary>
    public TimeSpan AnnouncementDistance { get; init; } = TimeSpan.FromMinutes(1);
}