using AIStudio.Tools;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Tests.Provider;

/// <summary>
/// Collects the notifications about a provider for which requests wait, the way the window gets them.
/// </summary>
/// <remarks>
/// The message bus serves every test, so only the notifications of one provider count.
/// </remarks>
internal sealed class WaitNoticeCollector : IMessageBusReceiver, IDisposable
{
    private readonly Lock collectorLock = new();
    private readonly List<DataWarningMessage> shown = [];
    private readonly string notificationKey;
    private bool isVisible;

    public WaitNoticeCollector(string providerKey)
    {
        this.notificationKey = $"provider-wait-{providerKey}";
        MessageBus.INSTANCE.RegisterComponent(this);
        MessageBus.INSTANCE.ApplyFilters(this, [], [Event.SHOW_WARNING, Event.HIDE_NOTIFICATION]);
    }

    /// <summary>
    /// Every notification which was shown, also those which are gone.
    /// </summary>
    public IReadOnlyList<DataWarningMessage> Shown
    {
        get
        {
            lock (this.collectorLock)
                return [..this.shown];
        }
    }

    /// <summary>
    /// Whether a notification stands in the window right now.
    /// </summary>
    public bool IsVisible
    {
        get
        {
            lock (this.collectorLock)
                return this.isVisible;
        }
    }

    public void Dispose() => MessageBus.INSTANCE.Unregister(this);

    public Task ProcessMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data)
    {
        lock (this.collectorLock)
            switch (triggeredEvent)
            {
                case Event.SHOW_WARNING when data is DataWarningMessage warning && warning.Key == this.notificationKey:
                    this.shown.Add(warning);
                    this.isVisible = true;
                    break;

                case Event.HIDE_NOTIFICATION when data is string key && key == this.notificationKey:
                    this.isVisible = false;
                    break;
            }

        return Task.CompletedTask;
    }

    public Task<MessageBusAnswer<TResult>> ProcessMessageWithResult<TPayload, TResult>(ComponentBase? sendingComponent, Event triggeredEvent, TPayload? data) => Task.FromResult(MessageBusAnswer<TResult>.NONE);
}