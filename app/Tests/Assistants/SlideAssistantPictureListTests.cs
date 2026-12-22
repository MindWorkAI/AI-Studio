using AIStudio.Assistants.SlideBuilder;
using AIStudio.Chat;

namespace AIStudio.Tests.Assistants;

/// <summary>
/// Checks what the model learns about the pictures for the slides, depending on what it gets of the attached images.
/// </summary>
[TestFixture]
public sealed class SlideAssistantPictureListTests
{
    private static readonly IReadOnlyList<FileAttachment> PICTURES =
    [
        new FileAttachmentImage("Fahrräder ä ß 日本.png", "/pictures/Fahrräder ä ß 日本.png", 1_024),
        new FileAttachmentImage("plant.jpg", "/pictures/plant.jpg", 2_048),
    ];

    [Test]
    public void DescribedPicturesNameTheirTexts()
    {
        var list = SlideAssistant.PromptPictureList(PICTURES, ImageDelivery.DESCRIBED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(list, Does.Contain("Image 1 describes picture 1").And.Contain("up to Image 2"));
            Assert.That(list, Does.Contain("- Picture 1: Fahrräder ä ß 日本.png").And.Contain("- Picture 2: plant.jpg"));
        }
    }

    [Test]
    public void ASingleDescribedPictureNamesItsText() => Assert.That(SlideAssistant.PromptPictureList([PICTURES[0]], ImageDelivery.DESCRIBED), Does.Contain("as Image 1.").And.Not.Contain("up to"));

    [Test]
    public void NativePicturesAreTheFirstImages() => Assert.That(SlideAssistant.PromptPictureList(PICTURES, ImageDelivery.NATIVE), Does.Contain("start with these pictures, in this order"));

    [Test]
    public void APictureWhichDoesNotReachTheModelIsPlacedByItsName([Values(ImageDelivery.LEFT_OUT, ImageDelivery.NOT_PREPARED)] ImageDelivery delivery) => Assert.That(SlideAssistant.PromptPictureList(PICTURES, delivery), Does.Contain("You cannot see these pictures.").And.Contain("plant.jpg"));

    [Test]
    public void WithoutPicturesThereIsNoList() => Assert.That(SlideAssistant.PromptPictureList([], ImageDelivery.DESCRIBED), Is.Empty);
}