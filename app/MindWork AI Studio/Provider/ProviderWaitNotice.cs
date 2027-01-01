namespace AIStudio.Provider;

/// <summary>
/// Tells the user that a request waits for its provider, for as long as it does.
/// </summary>
/// <remarks>
/// Several requests may wait for the same provider at once, such as those of two chats or of a batch. The user reads about
/// it once: the first request to wait shows the notification, and the last one to go on removes it. Each request has a
/// notice of its own, which ends when it is disposed, no matter whether the request got its answer, failed, or was stopped.
/// </remarks>
/// <param name="providerKey">Identifies the provider among those the user configured.</param>
internal sealed class ProviderWaitNotice(string providerKey) : IAsyncDisposable
{
    /// <summary>
    /// How many requests wait for each provider, by the key of the notification.
    /// </summary>
    private static readonly Dictionary<string, int> WAITING_REQUESTS = [];

    /// <summary>
    /// Guards WAITING_REQUESTS, and keeps showing and removing a notification in order.
    /// </summary>
    private static readonly SemaphoreSlim GATE = new(1, 1);

    private readonly string notificationKey = $"provider-wait-{providerKey}";
    private bool isWaiting;

    /// <summary>
    /// Shows the notification, unless another request which waits for the same provider did so already.
    /// </summary>
    /// <param name="message">The localized text, which says why the request waits.</param>
    public async Task ShowAsync(string message)
    {
        if (this.isWaiting)
            return;

        await GATE.WaitAsync();
        try
        {
            this.isWaiting = true;
            var numWaiting = WAITING_REQUESTS.GetValueOrDefault(this.notificationKey) + 1;
            WAITING_REQUESTS[this.notificationKey] = numWaiting;
            if (numWaiting is 1)
                await MessageBus.INSTANCE.SendWarning(new(AppIcons.PENDING, message, StaysUntilClosed: true, Key: this.notificationKey));
        }
        finally
        {
            GATE.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (!this.isWaiting)
            return;

        await GATE.WaitAsync();
        try
        {
            this.isWaiting = false;
            var numWaiting = WAITING_REQUESTS[this.notificationKey] - 1;
            if (numWaiting > 0)
            {
                WAITING_REQUESTS[this.notificationKey] = numWaiting;
                return;
            }

            WAITING_REQUESTS.Remove(this.notificationKey);
            await MessageBus.INSTANCE.HideNotification(this.notificationKey);
        }
        finally
        {
            GATE.Release();
        }
    }
}