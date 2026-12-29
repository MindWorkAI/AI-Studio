using System.Collections.Concurrent;

namespace AIStudio.Tools.Mail;

/// <summary>
/// Writes into the log what mail servers can do, in words for somebody who does not know IMAP, and only when there is something new to say.
/// </summary>
/// <remarks>
/// On the level Info, so the line is there in a release as well: it tells the support which way a
/// mailbox is synced, and an organization what its own mail server offers. A mailbox connects several
/// times an hour, though, and its server offers the same each time. So the line comes with the first
/// connection, again whenever the user asks for something, cf. Repeat, and when the server says
/// something else than before, e.g., since the first sign-in failed or somebody updated the server.
/// </remarks>
/// <param name="logger">The logger of whoever connects.</param>
internal sealed class MailServerCapabilitiesLog(ILogger logger)
{
    /// <summary>
    /// What the log says about the servers already, by the ids of the mailboxes.
    /// </summary>
    private readonly ConcurrentDictionary<string, string> knownAnswers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Makes the next connection of a mailbox write the line again, although nothing changed.
    /// </summary>
    /// <remarks>
    /// For whatever the user asks for by hand: whoever is told by the support to refresh a mailbox and
    /// to send the log finds the line right there.
    /// </remarks>
    /// <param name="mailboxId">The ID of the mailbox.</param>
    public void Repeat(string mailboxId) => this.knownAnswers.TryRemove(mailboxId, out _);

    /// <summary>
    /// Writes what the server of a mailbox can do, unless the log says so already.
    /// </summary>
    /// <remarks>
    /// Many servers name everything only after the sign-in. When that failed, nobody knows yet what the
    /// server can do, so the line says no more than whether it takes a password at all. The names from
    /// before the sign-in often tell why it failed, e.g., LOGINDISABLED, or AUTH=NTLM without AUTH=PLAIN.
    /// </remarks>
    /// <param name="mailboxId">The ID of the mailbox.</param>
    /// <param name="isSignedIn">Whether the sign-in succeeded.</param>
    /// <param name="capabilities">What the server offers.</param>
    public void Write(string mailboxId, bool isSignedIn, MailServerCapabilities capabilities)
    {
        var answer = $"{isSignedIn}: {capabilities.NamesText}";
        if (this.knownAnswers.TryGetValue(mailboxId, out var knownAnswer) && knownAnswer == answer)
            return;

        this.knownAnswers[mailboxId] = answer;
        if (isSignedIn)
            logger.LogInformation("The mail server of mailbox '{MailboxId}' {Explanation}. All its capabilities after the sign-in: {Capabilities}.", mailboxId, capabilities.Explanation, capabilities.NamesText);
        else
            logger.LogInformation(
                "Signing in to the mail server of mailbox '{MailboxId}' did not succeed. The server says that it {PasswordSignIn}. All its capabilities before the sign-in, of which many servers name only a part: {Capabilities}.",
                mailboxId,
                capabilities.AcceptsPassword ? "accepts a username and a password" : "accepts no username and password, only other ways to sign in",
                capabilities.NamesText);
    }
}