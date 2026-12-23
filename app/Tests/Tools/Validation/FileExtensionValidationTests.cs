using AIStudio.Chat;
using AIStudio.Tests.Tools.ImageDescriptions;
using AIStudio.Tools.ImageDescriptions;
using AIStudio.Tools.Validation;

namespace AIStudio.Tests.Tools.Validation;

/// <summary>
/// Checks which images the user can attach, and that a refused one names its file and the reason.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class FileExtensionValidationTests
{
    private NotificationCollector notifications = null!;

    [SetUp]
    public void CollectNotifications() => this.notifications = new NotificationCollector();

    [TearDown]
    public void StopCollecting() => this.notifications.Dispose();

    [TestCase(ImageDelivery.DESCRIBED)]
    [TestCase(ImageDelivery.NATIVE)]
    public async Task AnImageCanBeAttachedWhenTheAILearnsAboutIt(ImageDelivery delivery)
    {
        var isValid = await Validate("photo.png", new(delivery, AttachedImageIssue.NONE, AIStudio.Settings.Provider.NONE));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isValid, Is.True);
            Assert.That(this.notifications.Warnings, Is.Empty);
        }
    }

    [Test]
    public async Task ATemplateTakesAnImageWhateverTheSettingsSayNow() => Assert.That(await Validate("photo.png", null), Is.True, "Which model gets the image is open until somebody uses the template.");

    [Test]
    public async Task ARefusedImageNamesItsFileAndTheReason()
    {
        var issues = Enum.GetValues<AttachedImageIssue>().Except([AttachedImageIssue.NONE]).ToList();
        foreach (var issue in issues)
            Assert.That(await Validate("Straßenplan 日本.png", AttachedImageCheck.LeftOut(issue)), Is.False);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.notifications.Warnings, Is.EqualTo(issues.Select(issue => string.Format(issue.MessageForAttaching, "Straßenplan 日本.png"))));
            Assert.That(this.notifications.Warnings, Is.Unique.And.All.Contain("Straßenplan 日本.png"));
        }
    }

    [Test]
    public async Task AFormatWhichNobodyCanPrepareIsRefusedInEveryCase()
    {
        var isValid = await Validate("photo.heic", new(ImageDelivery.DESCRIBED, AttachedImageIssue.NONE, AIStudio.Settings.Provider.NONE));

        Assert.That(isValid, Is.False);
    }

    private static Task<bool> Validate(string fileName, AttachedImageCheck? imageCheck) => FileExtensionValidation.IsExtensionValidWithNotifyAsync(FileExtensionValidation.UseCase.ATTACHING_CONTENT, Path.Combine(Path.GetTempPath(), fileName), imageCheck);
}