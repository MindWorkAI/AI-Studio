using System.Collections.Concurrent;

using AIStudio.AIOperations;
using AIStudio.Provider;

namespace AIStudio.Tests.AIOperations;

/// <summary>
/// Plays an AI task: it answers what the test says, and notes what it was asked and which provider it would have used.
/// </summary>
/// <param name="answer">Answers a request.</param>
internal sealed class PlayedAIOperation<TRequest, TResult>(Func<TRequest, TResult> answer) : IAIOperation<TRequest, TResult>
{
    private readonly ConcurrentQueue<TRequest> requests = new();
    private readonly ConcurrentQueue<string> providerIds = new();

    /// <summary>
    /// What the AI task was asked, in order.
    /// </summary>
    public IReadOnlyList<TRequest> Requests => [..this.requests];

    /// <summary>
    /// The IDs of the providers chosen for these requests, in order.
    /// </summary>
    public IReadOnlyList<string> ProviderIds => [..this.providerIds];

    public string Id => "Played";

    public AIStudio.Tools.Components Component => AIStudio.Tools.Components.NONE;

    public ConfidenceLevel GetRequiredConfidence(TRequest request) => ConfidenceLevel.NONE;

    public Task<TResult> RunAsync(TRequest request, AIOperationContext context, CancellationToken token = default)
    {
        this.requests.Enqueue(request);
        this.providerIds.Enqueue(context.Provider.Id);
        return Task.FromResult(answer(request));
    }
}