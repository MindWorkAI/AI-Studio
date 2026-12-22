using System.Collections.Concurrent;

using AIStudio.AIOperations;
using AIStudio.AIOperations.ImageDescription;
using AIStudio.Provider;

namespace AIStudio.Tests.Tools.ImageDescriptions;

/// <summary>
/// Plays the AI task which describes images: it answers with what the test says, and notes what it was asked.
/// </summary>
internal sealed class PlayedImageDescription : IAIOperation<ImageDescriptionRequest, ImageDescriptionResult>
{
    private readonly ConcurrentQueue<ImageDescriptionRequest> requests = new();

    /// <summary>
    /// What the AI task was asked, in order. Several requests may arrive at the same time.
    /// </summary>
    public IReadOnlyList<ImageDescriptionRequest> Requests => [..this.requests];

    public ImageDescriptionResult Result { get; set; } = ImageDescriptionResult.Answered(new DescribedImage { Description = "A photo of a bicycle." });

    /// <summary>
    /// What the AI task returns to its first request instead; null for nothing else.
    /// </summary>
    public ImageDescriptionResult? FirstResult { get; set; }

    public Action? BeforeAnswering { get; set; }

    /// <summary>
    /// What happens before the AI task answers, with the token of its request.
    /// </summary>
    public Func<CancellationToken, Task>? WhileAnswering { get; set; }

    public string Id => "Played";

    public AIStudio.Tools.Components Component => AIStudio.Tools.Components.NONE;

    public void Answers(DescribedImage image) => this.Result = ImageDescriptionResult.Answered(image);

    public ConfidenceLevel GetRequiredConfidence(ImageDescriptionRequest request) => request.Restrictions.ProviderConfidence;

    public async Task<ImageDescriptionResult> RunAsync(ImageDescriptionRequest request, AIOperationContext context, CancellationToken token = default)
    {
        this.requests.Enqueue(request);
        this.BeforeAnswering?.Invoke();
        if (this.WhileAnswering is { } whileAnswering)
            await whileAnswering(token);

        return this.FirstResult is { } first && this.requests.Count is 1 ? first : this.Result;
    }
}