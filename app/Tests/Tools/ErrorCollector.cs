using AIStudio.Tools;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Counts the error messages with one text, out of whatever other tests send meanwhile.
/// </summary>
internal sealed class ErrorCollector(string message) : IMessageBusReceiver
{
    private int count;

    public int Count => Volatile.Read(ref this.count);

    public Task ProcessMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data)
    {
        if (triggeredEvent is Event.SHOW_ERROR && data is DataErrorMessage error && error.Message == message)
            Interlocked.Increment(ref this.count);

        return Task.CompletedTask;
    }

    public Task<MessageBusAnswer<TResult>> ProcessMessageWithResult<TPayload, TResult>(ComponentBase? sendingComponent, Event triggeredEvent, TPayload? data) => Task.FromResult(MessageBusAnswer<TResult>.NONE);
}