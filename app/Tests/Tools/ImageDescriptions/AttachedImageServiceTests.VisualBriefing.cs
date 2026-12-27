using AIStudio.AIOperations.ImageDescription;
using AIStudio.Assistants.VisualBriefing;
using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.ImageDescriptions;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ImageDescriptions;

/// <summary>
/// Checks what the Visual Briefing assistant makes of images nobody can describe, and of another describing model.
/// </summary>
public sealed partial class AttachedImageServiceTests
{
    [Test]
    public async Task ABriefingStopsWhenNobodyCanDescribeAnImage()
    {
        this.descriptionOperation.Result = ImageDescriptionResult.NotAnswered("The model wrote no JSON.");

        var exception = await Assert.ThrowsAsync<VisualBriefingBuildException>(() => this.RunEvidenceStageAsync("Fahrräder ä ß 日本.png"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.Code, Is.EqualTo(VisualBriefingFailureCode.IMAGES_UNAVAILABLE), "What the model made up about the image would stay in the stored evidence.");
            Assert.That(exception.TechnicalDetails, Does.Not.Contain("Fahrräder"), "The user passes the technical details on to others.");
            Assert.That(this.notifications.Errors.Single(), Does.Contain("Fahrräder ä ß 日本.png"), "The user has to know which image to replace.");
        }
    }

    [Test]
    public async Task ABriefingStopsWhenTheAIGetsNoImages()
    {
        this.UseMode(ImageInputMode.DISABLED);

        var exception = await Assert.ThrowsAsync<VisualBriefingBuildException>(() => this.RunEvidenceStageAsync("photo.png"));

        Assert.That(exception!.Code, Is.EqualTo(VisualBriefingFailureCode.IMAGES_UNAVAILABLE));
    }

    [Test]
    public void TheEvidenceOfABriefingDependsOnTheModelWhichDescribesTheImages()
    {
        var byLocalModel = VisualBriefingBuildOrchestrator.ComputeImageFingerprint(this.CheckFor(this.localProvider));
        var byCloudModel = VisualBriefingBuildOrchestrator.ComputeImageFingerprint(this.CheckFor(this.cloudProvider));
        this.UseMode(ImageInputMode.NATIVE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(byLocalModel, Is.Not.Empty.And.Not.EqualTo(byCloudModel));
            Assert.That(VisualBriefingBuildOrchestrator.ComputeImageFingerprint(this.CheckFor(this.localProvider)), Is.Empty, "The fingerprints name the model of the briefing anyway, and stored builds keep theirs.");
            Assert.That(VisualBriefingBuildOrchestrator.ComputeImageFingerprint(null), Is.Empty);
        }
    }

    private AttachedImageCheck CheckFor(AIStudio.Settings.Provider provider) => this.service.Check(provider, ChatRestrictions.NONE, AIStudio.Tools.Components.VISUAL_BRIEFING_ASSISTANT);

    private Task RunEvidenceStageAsync(string fileName) => new StructuredLlmStageRunner(this.service, NullLogger<StructuredLlmStageRunner>.Instance).RunAsync<VisualBriefingEvidenceResponse>(
        this.localProvider, Profile.NO_PROFILE, ChatRestrictions.NONE, "contract", "prompt", this.Message("prompt", fileName).Content!.FileAttachments, "question",
        VisualBriefingBuildStage.EVIDENCE, Guid.NewGuid(), Guid.NewGuid(), _ => null, CancellationToken.None);
}