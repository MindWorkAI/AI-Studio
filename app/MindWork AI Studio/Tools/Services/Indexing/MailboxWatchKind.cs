namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// How AI Studio learns about new mails between two syncs of a mailbox, cf. MailboxWatch.
/// </summary>
internal enum MailboxWatchKind
{
    /// <summary>
    /// Nothing is known yet, e.g., since the first sync is still going on.
    /// </summary>
    NONE,

    /// <summary>
    /// The server announces changes in the watched folder on its own.
    /// </summary>
    SERVER_ANNOUNCES,

    /// <summary>
    /// The server announces nothing, so AI Studio asks it about the watched folder every minute.
    /// </summary>
    SERVER_IS_ASKED,

    /// <summary>
    /// The last sync left something undone, so there is nothing to compare the mailbox with. Only the syncs at the interval notice changes until one of them gets through everything.
    /// </summary>
    ONLY_SYNCS,

    /// <summary>
    /// The connection broke too often, so AI Studio keeps none anymore. Only the syncs at the interval notice changes.
    /// </summary>
    GIVEN_UP,
}