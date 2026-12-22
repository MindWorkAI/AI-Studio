using AIStudio.AIOperations;
using AIStudio.AIOperations.ImageDescription;
using AIStudio.Provider;
using AIStudio.Tools.Rust;

namespace AIStudio.Tests.Tools.ImageDescriptions;

/// <summary>
/// Plays the AI task which describes images: it answers with what the test says, and notes what it was asked.
/// </summary>
internal sealed class PlayedImageDescription : IAIOperation<ImageDescriptionRequest, ImageDescriptionResult>
{
    public List<ImageDescriptionRequest> Requests { get; } = [];

    public ImageDescriptionResult Result { get; set; } = new(true, string.Empty, ModelImageErrorCode.NONE, new DescribedImage { Description = "A photo of a bicycle." });

    public Action? BeforeAnswering { get; set; }

    public string Id => "Played";

    public AIStudio.Tools.Components Component => AIStudio.Tools.Components.NONE;

    public void Answers(DescribedImage image) => this.Result = new(true, string.Empty, ModelImageErrorCode.NONE, image);

    public ConfidenceLevel GetRequiredConfidence(ImageDescriptionRequest request) => request.Restrictions.ProviderConfidence;

    public Task<ImageDescriptionResult> RunAsync(ImageDescriptionRequest request, AIOperationContext context, CancellationToken token = default)
    {
        this.Requests.Add(request);
        this.BeforeAnswering?.Invoke();
        return Task.FromResult(this.Result);
    }
}