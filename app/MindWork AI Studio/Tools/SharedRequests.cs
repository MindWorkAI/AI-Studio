namespace AIStudio.Tools;

/// <summary>
/// Lets everybody who asks for the same thing at the same time share one request.
/// </summary>
/// <remarks>
/// For work which is worth doing only once, such as asking a model about an image: several chats and the runs of an
/// assistant may need the same at once, before anything of it is stored. It keeps no results: whoever asks after the
/// request ended starts another one, so a cache or a store has to answer first.<br/><br/>
///
/// The request belongs to nobody in particular. It runs on until it ends or until the last one who waits for it gave up,
/// so one canceled chat does not take the result away from another one.
/// </remarks>
/// <typeparam name="TKey">What tells two requests apart.</typeparam>
/// <typeparam name="TResult">What a request returns.</typeparam>
public sealed class SharedRequests<TKey, TResult> where TKey : notnull
{
    private readonly Lock guard = new();
    private readonly Dictionary<TKey, SharedRequest> requests = [];

    /// <summary>
    /// Waits for the running request of a key, or starts one.
    /// </summary>
    /// <param name="key">What is asked for.</param>
    /// <param name="request">The work. Its token is canceled once nobody waits for the result anymore; it is never the token of a single caller.</param>
    /// <param name="token">Stops waiting.</param>
    /// <returns>The result, the same one for everybody who waits. An exception of the request reaches all of them as well.</returns>
    /// <exception cref="OperationCanceledException">The caller stopped waiting.</exception>
    public async Task<TResult> RunAsync(TKey key, Func<CancellationToken, Task<TResult>> request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();

        SharedRequest shared;
        lock (this.guard)
        {
            if (!this.requests.TryGetValue(key, out var running))
            {
                running = new SharedRequest(request);
                this.requests.Add(key, running);
            }

            running.WaitingCallers++;
            shared = running;
        }

        try
        {
            return await shared.Result.WaitAsync(token);
        }
        finally
        {
            this.StopWaiting(key, shared);
        }
    }

    private void StopWaiting(TKey key, SharedRequest shared)
    {
        lock (this.guard)
        {
            if (--shared.WaitingCallers > 0)
                return;

            this.requests.Remove(key);
        }

        // Does nothing to a request which ended already:
        shared.Cancel();
    }

    /// <summary>
    /// A running request and how many callers wait for it.
    /// </summary>
    private sealed class SharedRequest
    {
        // Never disposed: without a timer and a wait handle it holds nothing, and the request may still look at its token
        // after the last caller gave up:
        private readonly CancellationTokenSource cancellation = new();

        public SharedRequest(Func<CancellationToken, Task<TResult>> request)
        {
            var token = this.cancellation.Token;

            // On a thread of its own, since whoever starts it holds the lock:
            this.Result = Task.Run(() => request(token), CancellationToken.None);
        }

        public Task<TResult> Result { get; }

        public int WaitingCallers { get; set; }

        public void Cancel() => this.cancellation.Cancel();
    }
}