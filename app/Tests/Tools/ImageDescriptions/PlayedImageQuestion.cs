using AIStudio.AIOperations;
using AIStudio.AIOperations.ImageQuestion;
using AIStudio.Provider;

namespace AIStudio.Tests.Tools.ImageDescriptions;

/// <summary>
/// Plays the AI task which answers questions about images: it answers with what the test says, and notes what it was asked.
/// </summary>
internal sealed class PlayedImageQuestion : IAIOperation<ImageQuestionRequest, ImageQuestionResult>
{
    public List<ImageQuestionRequest> Requests { get; } = [];

    public ImageQuestionResult Result { get; set; } = ImageQuestionResult.Answered("It is red.");

    public Action? BeforeAnswering { get; set; }

    public string Id => "Played";

    public AIStudio.Tools.Components Component => AIStudio.Tools.Components.NONE;

    public void Answers(string answer) => this.Result = ImageQuestionResult.Answered(answer);

    public ConfidenceLevel GetRequiredConfidence(ImageQuestionRequest request) => request.Restrictions.ProviderConfidence;

    public Task<ImageQuestionResult> RunAsync(ImageQuestionRequest request, AIOperationContext context, CancellationToken token = default)
    {
        this.Requests.Add(request);
        this.BeforeAnswering?.Invoke();
        return Task.FromResult(this.Result);
    }
}