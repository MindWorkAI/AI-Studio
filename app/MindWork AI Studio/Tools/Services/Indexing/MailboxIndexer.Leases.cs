using System.Collections.Concurrent;
using System.Diagnostics;

using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Services.Indexing;

/// <remarks>
/// Whoever wants to read or write a mail outside a sync borrows the connection of the mailbox. A
/// connection of its own would mean another sign-in for every mail somebody looks at, and another
/// place which has to know when not to sign in.
/// </remarks>
internal sealed partial class MailboxIndexer
{
    /// <summary>
    /// What ends the lease of each mailbox once the mailbox is deleted.
    /// </summary>
    /// <remarks>
    /// None is disposed of, since StopTracking may cancel it at any moment. Without a timer, there is
    /// nothing to release.
    /// </remarks>
    private readonly ConcurrentDictionary<string, CancellationTokenSource> activeLeases = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// How long somebody may work with a connection they borrowed. Only tests set another time.
    /// </summary>
    /// <remarks>
    /// A sync of the mailbox waits meanwhile, and every other data source waits for that sync.
    /// </remarks>
    internal TimeSpan LeaseLimit { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Lets somebody outside a sync work with the connection of a mailbox.
    /// </summary>
    /// <param name="indexStore">The index store, which keeps the refused sign-ins.</param>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <param name="findMailbox">Finds the settings of the mailbox, or null when it is no longer configured. Asked once the connection is free, since they may have changed until then.</param>
    /// <param name="waitLimit">How long to wait at most until the connection is free, or Timeout.InfiniteTimeSpan.</param>
    /// <param name="useAsync">The work.</param>
    /// <param name="stopToken">Tells that the caller lost interest, cf. MailboxLease.ThrowIfStopped.</param>
    /// <typeparam name="T">What the work returns.</typeparam>
    /// <returns>What came of it.</returns>
    /// <exception cref="OperationCanceledException">The caller lost interest.</exception>
    public Task<MailboxLeaseResult<T>> LeaseAsync<T>(IndexStoreClient indexStore, string mailboxId, Func<DataSourceMailbox?> findMailbox, TimeSpan waitLimit, Func<MailboxLease, Task<T>> useAsync, CancellationToken stopToken) =>
        this.LeaseAsync(mailboxId, findMailbox, waitLimit, (mailbox, token) => this.SignInAsync(indexStore, mailbox, false, token), useAsync, stopToken);

    /// <summary>
    /// Lets somebody outside a sync work with the connection of a mailbox. Nobody but the given function signs in, and it is asked once at most.
    /// </summary>
    internal async Task<MailboxLeaseResult<T>> LeaseAsync<T>(string mailboxId, Func<DataSourceMailbox?> findMailbox, TimeSpan waitLimit, Func<DataSourceMailbox, CancellationToken, Task<MailboxSignInResult>> signInAsync, Func<MailboxLease, Task<T>> useAsync, CancellationToken stopToken)
    {
        using var pass = await this.connectionGates.EnterAsync(mailboxId, waitLimit, stopToken);
        if (pass is null)
            return new(MailboxLeaseStatus.BUSY);

        //
        // Registered before looking for the mailbox: whoever deletes it now either ends this lease,
        // or did so before the settings are read.
        //
        var endSource = new CancellationTokenSource();
        this.activeLeases[mailboxId] = endSource;
        try
        {
            stopToken.ThrowIfCancellationRequested();
            if (findMailbox() is not { } mailbox)
                return new(MailboxLeaseStatus.NOT_AVAILABLE);

            if (!MailServerPolicy.Read(settingsManager).IsAllowed(mailbox.Host))
                return new(MailboxLeaseStatus.SERVER_NOT_ALLOWED);

            return await this.UseConnectionAsync(mailbox, signInAsync, useAsync, endSource.Token, stopToken);
        }
        catch (OperationCanceledException) when (endSource.IsCancellationRequested)
        {
            return new(MailboxLeaseStatus.NOT_AVAILABLE);
        }
        finally
        {
            this.activeLeases.TryRemove(mailboxId, out _);
        }
    }

    /// <summary>
    /// Works with the connection the watch holds, or with a new one, and gives it back.
    /// </summary>
    /// <remarks>
    /// A new connection is closed afterward. Without a watch, nobody would keep it, e.g., since the
    /// user paused the updates. And a watch which lost its connection needs a sync which leaves it
    /// another one: only a sync knows how the folders stand.
    /// </remarks>
    private async Task<MailboxLeaseResult<T>> UseConnectionAsync<T>(DataSourceMailbox mailbox, Func<DataSourceMailbox, CancellationToken, Task<MailboxSignInResult>> signInAsync, Func<MailboxLease, Task<T>> useAsync, CancellationToken endToken, CancellationToken stopToken)
    {
        var watchHeldConnection = this.watches.HoldsConnection(mailbox.Id);
        var taken = await this.watches.TakeAsync(mailbox, endToken);
        var connector = taken?.Connector;
        if (connector is null)
        {
            stopToken.ThrowIfCancellationRequested();

            // Not ended by the stop token: nobody knows whether the server counts half an attempt.
            var signInResult = await signInAsync(mailbox, endToken);
            if (signInResult.Connector is null)
                return ToLeaseResult<T>(signInResult);

            connector = signInResult.Connector;
        }

        var stopwatch = Stopwatch.StartNew();
        var isStillUsable = false;
        try
        {
            using var limitSource = CancellationTokenSource.CreateLinkedTokenSource(endToken);
            limitSource.CancelAfter(this.LeaseLimit);
            try
            {
                var value = await useAsync(new MailboxLease(connector, limitSource.Token, stopToken));
                isStillUsable = true;
                return new(MailboxLeaseStatus.DONE, value);
            }
            catch (OperationCanceledException e) when (stopToken.IsCancellationRequested && e.CancellationToken == stopToken)
            {
                // Only MailboxLease.ThrowIfStopped throws this, so no command was cut off:
                isStillUsable = true;
                throw;
            }
            catch (OperationCanceledException) when (limitSource.IsCancellationRequested && !endToken.IsCancellationRequested)
            {
                logger.LogWarning("Whoever borrowed the connection of mailbox '{MailboxId}' did not give it back within {Seconds:F0} seconds, so it is closed.", mailbox.Id, this.LeaseLimit.TotalSeconds);
                return new(MailboxLeaseStatus.TIMED_OUT);
            }
            catch (MailboxConnectionException e)
            {
                logger.LogWarning("The connection of mailbox '{MailboxId}' failed while it was borrowed: {Failure} ({ExceptionType}).", mailbox.Id, e.Failure, e.InnerException?.GetType().Name ?? "no inner exception");
                return new(MailboxLeaseStatus.CONNECTION_FAILED, Failure: e.Failure);
            }
        }
        finally
        {
            logger.LogInformation("The connection of mailbox '{MailboxId}' was borrowed for {Milliseconds} ms outside a sync. NewSignIn={IsNewSignIn}, StillUsable={IsStillUsable}.", mailbox.Id, stopwatch.ElapsedMilliseconds, taken is null, isStillUsable);
            if (taken is null)
            {
                await connector.DisposeAsync();
                if (watchHeldConnection)
                    this.watches.ReportConnectionLost(mailbox.Id);
            }
            else if (isStillUsable)
                await this.watches.GiveBackAsync(taken);
            else
                await this.watches.DropAsync(taken);
        }
    }

    private static MailboxLeaseResult<T> ToLeaseResult<T>(MailboxSignInResult signInResult) => signInResult switch
    {
        { AuthFailure: not null } => new(MailboxLeaseStatus.SIGN_IN_REFUSED),
        { Failure: MailboxConnectionFailure.SERVER_NOT_ALLOWED } => new(MailboxLeaseStatus.SERVER_NOT_ALLOWED),
        { Failure: { } failure } => new(MailboxLeaseStatus.CONNECTION_FAILED, Failure: failure),

        _ => new(MailboxLeaseStatus.PASSWORD_UNREADABLE),
    };

    /// <summary>
    /// Ends the lease of a mailbox which was deleted, even in the middle of a command.
    /// </summary>
    private void EndLease(string mailboxId)
    {
        // Not awaited: whoever deletes the mailbox need not wait for the server.
        if (this.activeLeases.TryGetValue(mailboxId, out var endSource))
            _ = endSource.CancelAsync();
    }
}