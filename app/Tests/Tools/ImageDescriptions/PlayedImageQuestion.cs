using System.Collections.Concurrent;

using AIStudio.AIOperations;
using AIStudio.AIOperations.ImageQuestion;
using AIStudio.Provider;

namespace AIStudio.Tests.Tools.ImageDescriptions;

/// <summary>
/// Plays the AI task which answers questions about images: it answers with what the test says, and notes what it was asked.
/// </summary>
internal sealed class PlayedImageQuestion : IAIOperation<ImageQuestionRequest, ImageQuestionResult>
{
    private readonly ConcurrentQueue<ImageQuestionRequest> requests = new();

    /// <summary>
    /// What the AI task was asked, in order. Several requests may arrive at the same time.
    /// </summary>
    public IReadOnlyList<ImageQuestionRequest> Requests => [..this.requests];

    public ImageQuestionResult Result { get; set; } = ImageQuestionResult.Answered("It is red.");

    /// <summary>
    /// What the AI task returns to its first request instead; null for nothing else.
    /// </summary>
    public ImageQuestionResult? FirstResult { get; set; }

    public Action? BeforeAnswering { get; set; }

    public string Id => "Played";

    public AIStudio.Tools.Components Component => AIStudio.Tools.Components.NONE;

    public void Answers(string answer) => this.Result = ImageQuestionResult.Answered(answer);

    public ConfidenceLevel GetRequiredConfidence(ImageQuestionRequest request) => request.Restrictions.ProviderConfidence;

    public Task<ImageQuestionResult> RunAsync(ImageQuestionRequest request, AIOperationContext context, CancellationToken token = default)
    {
        this.requests.Enqueue(request);
        this.BeforeAnswering?.Invoke();
        return Task.FromResult(this.FirstResult is { } first && this.requests.Count is 1 ? first : this.Result);
    }
}