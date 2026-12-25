using AIStudio.Settings;
using AIStudio.Settings.DataModel;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks that a released feature works for everybody, whatever the settings say about previews.
/// </summary>
/// <remarks>
/// A released feature keeps its value in PreviewFeatures, because older settings and configuration
/// plugins still name it. That value must neither be needed anymore nor get in the way.
/// </remarks>
[TestFixture]
public sealed class ReleasedPreviewFeaturesTests
{
    [Test]
    public void MathematicsNeedsNoPreview()
    {
        var settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settingsManager.ConfigurationData.App.EnabledPreviewFeatures, Is.Empty);
            Assert.That(PreviewFeatures.PRE_MATHEMATICS_2026.IsReleased, Is.True);
            Assert.That(PreviewFeatures.PRE_MATHEMATICS_2026.IsEnabled(settingsManager), Is.True);
        }
    }

    [Test]
    public void NoLevelOffersMathematicsAsAPreview([Values] PreviewVisibility visibility)
    {
        Assert.That(visibility.GetPreviewFeatures(), Does.Not.Contain(PreviewFeatures.PRE_MATHEMATICS_2026));
    }

    [Test]
    public void SettingsWhichStillNameMathematicsLoseNothing()
    {
        var settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
        settingsManager.ConfigurationData.App.EnabledPreviewFeatures = PreviewVisibility.PROTOTYPE.FilterPreviewFeatures([PreviewFeatures.PRE_MATHEMATICS_2026, PreviewFeatures.PRE_MAILBOXES_2026]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settingsManager.ConfigurationData.App.EnabledPreviewFeatures, Is.EquivalentTo(new[] { PreviewFeatures.PRE_MAILBOXES_2026 }), "The other previews stay switched on.");
            Assert.That(PreviewFeatures.PRE_MATHEMATICS_2026.IsEnabled(settingsManager), Is.True);
        }
    }
}