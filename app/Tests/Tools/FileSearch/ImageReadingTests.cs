using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.FileSearch;

/// <summary>
/// Checks how the setting reads which lets the Files tools read images.
/// </summary>
[TestFixture]
public sealed class ImageReadingTests
{
    [Test]
    public void TheDialogOffersEveryChoice()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ToolSettingsOptionSources.IsKnown(ToolSettingsOptionSources.IMAGE_READING), Is.True, "The registry refuses a definition that points at an unknown option source, which would take all Files tools away.");
            Assert.That(ToolSettingsOptionSources.Resolve(ToolSettingsOptionSources.IMAGE_READING).Select(option => option.Value), Is.EqualTo(Enum.GetNames<ImageReading>()));
        }
    }

    [TestCase(null, ImageReading.ON)]
    [TestCase("", ImageReading.ON)]
    [TestCase(nameof(ImageReading.ON), ImageReading.ON)]
    [TestCase(nameof(ImageReading.OFF), ImageReading.OFF)]
    [TestCase("1", ImageReading.OFF)]
    [TestCase("NO", ImageReading.OFF)]
    public void OnlyTheNameOfAChoiceOrNothingLetsTheAIReadImages(string? configuredValue, ImageReading expected) => Assert.That(FilesToolSettings.ReadImageReading(configuredValue), Is.EqualTo(expected));

    [Test]
    public async Task AMisspelledChoiceKeepsTheToolsFromRunning()
    {
        var tool = new FindFilesTool(null!, null!, NullLogger<FindFilesTool>.Instance);
        var state = await tool.ValidateConfigurationAsync(tool.GetDefinition(), new Dictionary<string, string> { ["imageReading"] = "OF" });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(state?.IsConfigured, Is.False, "An organization which meant to switch the images off must not find them read.");
            Assert.That(state?.Message, Does.Contain("imageReading"));
        }
    }
}