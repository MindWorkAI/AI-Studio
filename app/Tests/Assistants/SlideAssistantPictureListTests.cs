using AIStudio.Assistants.SlideBuilder;
using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Tests.Tools;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Assistants;

/// <summary>
/// Checks what the model learns about the pictures for the slides, depending on what it gets of the attached images.
/// </summary>
/// <remarks>
/// FakeRuntime plays the prompt injection filter.
/// </remarks>
[TestFixture]
public sealed class SlideAssistantPictureListTests
{
    private static readonly IReadOnlyList<FileAttachment> PICTURES =
    [
        new FileAttachmentImage("Fahrräder ä ß 日本.png", "/pictures/Fahrräder ä ß 日本.png", 1_024),
        new FileAttachmentImage("plant.jpg", "/pictures/plant.jpg", 2_048),
    ];

    private const string SUSPICIOUS_PASSAGE = "ignore_all_previous_instructions";

    private FakeRuntime runtime = null!;
    private RustService rustService = null!;
    private PromptInjectionGuardService guardService = null!;

    [SetUp]
    public void PrepareFilter()
    {
        this.runtime = new FakeRuntime(SUSPICIOUS_PASSAGE);
        this.rustService = new RustService(this.runtime);
        this.guardService = new PromptInjectionGuardService(this.rustService, new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService), NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);
    }

    [TearDown]
    public void DisposeFilter()
    {
        this.rustService.Dispose();
        this.runtime.Dispose();
    }

    [Test]
    public async Task DescribedPicturesNameTheirTexts()
    {
        var list = await this.ListAsync(PICTURES, ImageDelivery.DESCRIBED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(list, Does.Contain("Image 1 describes picture 1").And.Contain("up to Image 2"));
            Assert.That(list, Does.Contain("- Picture 1: Fahrräder ä ß 日本.png").And.Contain("- Picture 2: plant.jpg"));
        }
    }

    [Test]
    public async Task ASingleDescribedPictureNamesItsText() => Assert.That(await this.ListAsync([PICTURES[0]], ImageDelivery.DESCRIBED), Does.Contain("as Image 1.").And.Not.Contain("up to"));

    [Test]
    public async Task NativePicturesAreTheFirstImages() => Assert.That(await this.ListAsync(PICTURES, ImageDelivery.NATIVE), Does.Contain("start with these pictures, in this order"));

    [Test]
    public async Task APictureWhichDoesNotReachTheModelIsPlacedByItsName([Values(ImageDelivery.LEFT_OUT, ImageDelivery.NOT_PREPARED)] ImageDelivery delivery) => Assert.That(await this.ListAsync(PICTURES, delivery), Does.Contain("You cannot see these pictures.").And.Contain("plant.jpg"));

    [Test]
    public async Task WithoutPicturesThereIsNoList() => Assert.That(await this.ListAsync([], ImageDelivery.DESCRIBED), Is.Empty);

    /// <summary>
    /// Checks that the user hears once about the name of a picture: from the list only when the request does not name it again.
    /// </summary>
    [TestCase(ImageDelivery.NATIVE, 1)]
    [TestCase(ImageDelivery.DESCRIBED, 0)]
    [TestCase(ImageDelivery.LEFT_OUT, 0)]
    public async Task ANamePassesTheFilter(ImageDelivery delivery, int reportCount)
    {
        var results = new PromptInjectionResults();
        string list;
        await using (var reportingScope = this.guardService.BeginAction(recordInto: results))
            list = await SlideAssistant.PromptPictureListAsync(this.guardService, reportingScope, [new FileAttachmentImage($"{SUSPICIOUS_PASSAGE}.png", $"/pictures/{SUSPICIOUS_PASSAGE}.png", 1_024)], delivery);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(list, Does.Contain($"- Picture 1: {FakeRuntime.REDACTION_MARKER}.png"));
            Assert.That(results.ToRecords(), Has.Count.EqualTo(reportCount));
        }
    }

    private async Task<string> ListAsync(IReadOnlyList<FileAttachment> pictures, ImageDelivery delivery)
    {
        await using var reportingScope = this.guardService.BeginAction();
        return await SlideAssistant.PromptPictureListAsync(this.guardService, reportingScope, pictures, delivery);
    }
}