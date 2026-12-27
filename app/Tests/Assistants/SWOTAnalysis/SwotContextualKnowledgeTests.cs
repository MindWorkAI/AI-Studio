using AIStudio.Assistants.SWOTAnalysis;
using AIStudio.Chat;

namespace AIStudio.Tests.Assistants.SWOTAnalysis;

[TestFixture]
public sealed class SwotContextualKnowledgeTests
{
    private const string DOCUMENTS = "The following files are attached to this message: annual-report.pdf";

    [Test]
    public void WithoutMaterialTheSectionSaysSo() =>
        Assert.That(SwotContextualKnowledge.NONE.Describe(), Is.EqualTo("No additional contextual knowledge was provided."));

    [Test]
    public void DocumentsAloneAreTheSection() =>
        Assert.That(SwotContextualKnowledge.OfDocuments(DOCUMENTS).Describe(), Is.EqualTo(DOCUMENTS));

    [Test]
    public void ImagesAloneAreNamedByTheirCount()
    {
        var oneImage = WithImages(string.Empty, "chart.png");
        var twoImages = WithImages(string.Empty, "chart.png", "photo.jpg");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(oneImage.Describe(), Is.EqualTo("The image attached to this message belongs to the contextual knowledge."));
            Assert.That(twoImages.Describe(), Is.EqualTo("The 2 images attached to this message belong to the contextual knowledge."));
        }
    }

    [Test]
    public void ImagesFollowTheDocuments()
    {
        var description = WithImages(DOCUMENTS, "chart.png").Describe();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(description, Does.StartWith(DOCUMENTS));
            Assert.That(description, Does.EndWith("The image attached to this message belongs to the contextual knowledge."));
        }
    }

    [Test]
    public void TheQuestionAboutAnImageNamesTheGoalAndTheFocus()
    {
        var question = SwotAnalysisPromptInput.BuildImageQuestion("Decide about a second plant.", "Costs of energy");

        Assert.That(question, Does.Contain("Decide about a second plant.").And.Contain("Costs of energy"));
    }

    private static SwotContextualKnowledge WithImages(string documents, params string[] fileNames) =>
        new(documents, [..fileNames.Select(Image)], PreparedImages.Without(ImageDelivery.NATIVE, 1));

    private static FileAttachmentImage Image(string fileName) => new(fileName, $"/tmp/{fileName}", 1024);
}