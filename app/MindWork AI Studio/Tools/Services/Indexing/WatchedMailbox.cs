using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// What a run leaves to the MailboxWatch which takes over its connection.
/// </summary>
/// <param name="Mailbox">The settings of the mailbox during the run.</param>
/// <param name="FolderPath">The folder whose changes the server announces, cf. MailFolderSelection.FindFolderToWatch: the inbox, or the folder the mailbox is limited to.</param>
/// <param name="Baseline">How the folders stood, or null when the run left something undone. Then the watch only keeps the connection for the next run, since every folder would look changed.</param>
/// <param name="ComparedUtc">When the run asked the server how all folders stand.</param>
/// <param name="HasMoreToDo">Whether the run was one step of several, so that the next one follows by itself.</param>
internal sealed record WatchedMailbox(DataSourceMailbox Mailbox, string FolderPath, MailboxBaseline? Baseline, DateTimeOffset ComparedUtc, bool HasMoreToDo)
{
    /// <summary>
    /// Whether another version of the settings signs in to the same account in the same way.
    /// </summary>
    /// <param name="mailbox">The settings of the mailbox now.</param>
    /// <returns>True when a connection made for the one may serve the other.</returns>
    public bool HasSameSignIn(DataSourceMailbox mailbox) =>
        this.Mailbox.Host == mailbox.Host &&
        this.Mailbox.Port == mailbox.Port &&
        this.Mailbox.TransportSecurity == mailbox.TransportSecurity &&
        this.Mailbox.AuthMethod == mailbox.AuthMethod &&
        this.Mailbox.PasswordEncoding == mailbox.PasswordEncoding &&
        this.Mailbox.Username == mailbox.Username;
}