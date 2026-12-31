using AIStudio.Settings;
using AIStudio.Settings.DataModel;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks that the tools for scientific literature stay a prototype which nobody sees unless they ask for it.
/// </summary>
/// <remarks>
/// The databases arrive over a long series of pull requests. Until then, only people who allow prototypes
/// and switch the feature on may find it; raising its level is a decision of its own.
/// </remarks>
[TestFixture]
public sealed class ScientificLiteraturePreviewTests
{
    [TestCase(PreviewVisibility.PROTOTYPE)]
    [TestCase(PreviewVisibility.EXPERIMENTAL)]
    public void PrototypesOfferScientificLiterature(PreviewVisibility visibility)
    {
        Assert.That(visibility.GetPreviewFeatures(), Does.Contain(PreviewFeatures.PRE_SCIENTIFIC_LITERATURE_2027));
    }

    [TestCase(PreviewVisibility.NONE)]
    [TestCase(PreviewVisibility.RELEASE_CANDIDATE)]
    [TestCase(PreviewVisibility.BETA)]
    [TestCase(PreviewVisibility.ALPHA)]
    public void LowerLevelsDoNotOfferScientificLiterature(PreviewVisibility visibility)
    {
        Assert.That(visibility.GetPreviewFeatures(), Does.Not.Contain(PreviewFeatures.PRE_SCIENTIFIC_LITERATURE_2027));
    }

    [Test]
    public void ScientificLiteratureCountsOnlyWhenSwitchedOn()
    {
        var settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
        var wasEnabledBefore = PreviewFeatures.PRE_SCIENTIFIC_LITERATURE_2027.IsEnabled(settingsManager);

        settingsManager.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_SCIENTIFIC_LITERATURE_2027);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PreviewFeatures.PRE_SCIENTIFIC_LITERATURE_2027.IsReleased, Is.False);
            Assert.That(wasEnabledBefore, Is.False, "New settings must not switch the prototype on.");
            Assert.That(PreviewFeatures.PRE_SCIENTIFIC_LITERATURE_2027.IsEnabled(settingsManager), Is.True);
        }
    }

    [Test]
    public void ScientificLiteratureHasADescription()
    {
        Assert.That(PreviewFeatures.PRE_SCIENTIFIC_LITERATURE_2027.PreviewDescription, Does.StartWith("Scientific Literature"), "The settings list the preview features by this text.");
    }
}