using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// Signs in to mailboxes with the password from the OS keyring, in a single attempt each time.
/// </summary>
/// <remarks>
/// Every refused attempt brings an account closer to being locked. Therefore, besides the connection
/// test of the dialog, this is the only place which signs in. A refusal is stored, and nobody signs in
/// again until the user saves a new password, tests the connection, or asks for another try. The
/// stored refusal is read right before the attempt: whoever waited for the connection may have
/// learned nothing of an attempt which was refused in the meantime.<br/><br/>
/// Only whoever passed the gate of the mailbox may call this, cf. MailboxConnectionGates.
/// </remarks>
/// <param name="settingsManager">The settings, which say which mail servers the organization allows.</param>
/// <param name="rustService">The runtime, which holds the password in the OS keyring.</param>
/// <param name="logger">The logger of the embedding service.</param>
internal sealed class MailboxSignIn(SettingsManager settingsManager, RustService rustService, ILogger logger)
{
    private readonly MailServerCapabilitiesLog capabilitiesLog = new(logger);

    /// <summary>
    /// Reads the password of a mailbox, or null when that fails. Only tests, which have no OS keyring, set another way.
    /// </summary>
    internal Func<DataSourceMailbox, Task<string?>> ReadPasswordAsync { get; init; } = async mailbox =>
    {
        var requestedSecret = await rustService.GetSecret(mailbox, SecretStoreType.DATA_SOURCE, isTrying: true);
        return requestedSecret.Success ? await requestedSecret.Secret.Decrypt(Program.ENCRYPTION) : null;
    };

    /// <summary>
    /// Makes the connection to sign in with. Only tests, which have a server of their own, set another way.
    /// </summary>
    internal Func<MailServerCapabilitiesLog, Task<ImapMailboxConnector>> CreateConnectorAsync { get; init; } = log => Task.FromResult(new ImapMailboxConnector(log));

    /// <summary>
    /// Writes what the server of a mailbox can do into the log once more, with the next sign-in.
    /// </summary>
    /// <param name="mailboxId">The id of the mailbox.</param>
    public void RepeatCapabilities(string mailboxId) => this.capabilitiesLog.Repeat(mailboxId);

    /// <summary>
    /// Signs in to a mailbox, unless its server refused that before.
    /// </summary>
    /// <param name="indexStore">The index store, which keeps the refused sign-ins.</param>
    /// <param name="mailbox">The mailbox.</param>
    /// <param name="isRetry">Whether the user asked for another try despite a refused sign-in.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The connection, or why there is none.</returns>
    public async Task<MailboxSignInResult> SignInAsync(IndexStoreClient indexStore, DataSourceMailbox mailbox, bool isRetry, CancellationToken token)
    {
        var storedAuthFailure = await indexStore.GetMailboxAuthFailureAsync(mailbox.Id, token);
        if (storedAuthFailure is not null && !isRetry)
        {
            logger.LogInformation("Not signing in to mailbox '{MailboxId}' because the server refused a sign-in on {FailedAtUtc:O}, and nobody has dealt with that yet.", mailbox.Id, storedAuthFailure.FailedAtUtc);
            return MailboxSignInResult.Refused(storedAuthFailure);
        }

        var password = await this.ReadPasswordAsync(mailbox);
        if (password is null)
        {
            logger.LogWarning("Could not read the password of mailbox '{MailboxId}' from the OS keyring.", mailbox.Id);
            return MailboxSignInResult.PASSWORD_UNREADABLE;
        }

        var connector = await this.CreateConnectorAsync(this.capabilitiesLog);
        var isReady = false;
        try
        {
            await connector.ConnectAsync(mailbox, password, MailServerPolicy.Read(settingsManager), token);
            if (storedAuthFailure is not null)
            {
                logger.LogInformation("Signing in to mailbox '{MailboxId}' worked again, so the refused sign-in on record is cleared.", mailbox.Id);
                await indexStore.ClearMailboxAuthFailureAsync(mailbox.Id, token);
            }

            isReady = true;
            return MailboxSignInResult.SignedIn(connector);
        }
        catch (MailboxConnectionException e)
        {
            logger.LogWarning("Signing in to mailbox '{MailboxId}' failed: {Failure} ({ExceptionType}).", mailbox.Id, e.Failure, e.InnerException?.GetType().Name ?? "no inner exception");

            //
            // A network which is down says nothing about the password, so only a refusal is recorded.
            // From now on, nobody signs in anymore, not even after a restart:
            //
            if (e.Failure is not MailboxConnectionFailure.AUTHENTICATION_FAILED)
                return MailboxSignInResult.Failed(e.Failure);

            var authFailure = MailboxAuthFailure.FromServerAnswer(e.InnerException?.Message ?? string.Empty);
            await indexStore.UpsertMailboxAuthFailureAsync(mailbox.Id, authFailure, token);
            return MailboxSignInResult.Refused(authFailure);
        }
        finally
        {
            if (!isReady)
                await connector.DisposeAsync();
        }
    }
}