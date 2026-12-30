using System.Collections.Concurrent;

namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// Lets one at a time work with the connection of each mailbox.
/// </summary>
/// <remarks>
/// Whoever finds no connection signs in. Without the gate, a second one would find none as well while
/// the first one still uses it, and sign in next to it. Behind the gate, it waits and goes on with the
/// same connection. Whoever waited longest comes next.
/// </remarks>
internal sealed class MailboxConnectionGates
{
    /// <summary>
    /// One gate per mailbox. None is ever removed, since somebody may still wait at the gate of a mailbox which was just deleted.
    /// </summary>
    private readonly ConcurrentDictionary<string, SemaphoreSlim> gates = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The right to work with the connection of one mailbox, until it is disposed of.
    /// </summary>
    private sealed class Pass(SemaphoreSlim gate) : IDisposable
    {
        private int isReturned;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref this.isReturned, 1) is 0)
                gate.Release();
        }
    }

    /// <summary>
    /// Waits until nobody else works with the connection of a mailbox.
    /// </summary>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <param name="waitLimit">How long to wait at most, or Timeout.InfiniteTimeSpan.</param>
    /// <param name="token">Ends the wait.</param>
    /// <returns>The pass, which the caller disposes of once it is done with the connection, or null when the time was up.</returns>
    public async Task<IDisposable?> EnterAsync(string mailboxId, TimeSpan waitLimit, CancellationToken token)
    {
        var gate = this.gates.GetOrAdd(mailboxId, _ => new SemaphoreSlim(1, 1));
        return await gate.WaitAsync(waitLimit, token) ? new Pass(gate) : null;
    }
}