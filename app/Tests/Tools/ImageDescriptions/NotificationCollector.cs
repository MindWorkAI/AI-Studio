using System.Collections.Concurrent;

using AIStudio.Tools;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Tests.Tools.ImageDescriptions;

/// <summary>
/// Collects the warnings and errors which the message bus delivers while a test runs.
/// </summary>
internal sealed class NotificationCollector : IMessageBusReceiver, IDisposable
{
    private readonly ConcurrentQueue<string> warnings = new();
    private readonly ConcurrentQueue<string> errors = new();

    public NotificationCollector()
    {
        MessageBus.INSTANCE.RegisterComponent(this);
        MessageBus.INSTANCE.ApplyFilters(this, [], [Event.SHOW_WARNING, Event.SHOW_ERROR]);
    }

    /// <summary>
    /// The texts of the warnings, in the order they arrived.
    /// </summary>
    public IReadOnlyList<string> Warnings => [..this.warnings];

    /// <summary>
    /// The texts of the errors, in the order they arrived.
    /// </summary>
    public IReadOnlyList<string> Errors => [..this.errors];

    public void Dispose() => MessageBus.INSTANCE.Unregister(this);

    public Task ProcessMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data)
    {
        switch (triggeredEvent)
        {
            case Event.SHOW_WARNING when data is DataWarningMessage warning:
                this.warnings.Enqueue(warning.Message);
                break;

            case Event.SHOW_ERROR when data is DataErrorMessage error:
                this.errors.Enqueue(error.Message);
                break;
        }

        return Task.CompletedTask;
    }

    public Task<MessageBusAnswer<TResult>> ProcessMessageWithResult<TPayload, TResult>(ComponentBase? sendingComponent, Event triggeredEvent, TPayload? data) => Task.FromResult(MessageBusAnswer<TResult>.NONE);
}