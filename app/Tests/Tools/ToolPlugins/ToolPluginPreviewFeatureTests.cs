using AIStudio.Settings;
using AIStudio.Settings.DataModel;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolPlugins;

/// <summary>
/// Checks that tool plugins stay a prototype which nobody sees unless they ask for it.
/// </summary>
/// <remarks>
/// Tool plugins grow over a series of pull requests. Until the series is complete, only people who
/// allow prototypes and switch the preview on may use them; raising its level is a decision of its own.
/// </remarks>
[TestFixture]
public sealed class ToolPluginPreviewFeatureTests
{
    [TestCase(PreviewVisibility.PROTOTYPE)]
    [TestCase(PreviewVisibility.EXPERIMENTAL)]
    public void PrototypesOfferToolPlugins(PreviewVisibility visibility)
    {
        Assert.That(visibility.GetPreviewFeatures(), Does.Contain(PreviewFeatures.PRE_TOOL_PLUGINS_2026));
    }

    [TestCase(PreviewVisibility.NONE)]
    [TestCase(PreviewVisibility.RELEASE_CANDIDATE)]
    [TestCase(PreviewVisibility.BETA)]
    [TestCase(PreviewVisibility.ALPHA)]
    public void LowerLevelsDoNotOfferToolPlugins(PreviewVisibility visibility)
    {
        Assert.That(visibility.GetPreviewFeatures(), Does.Not.Contain(PreviewFeatures.PRE_TOOL_PLUGINS_2026));
    }

    [Test]
    public void LoweringTheLevelLeavesToolPluginsOut()
    {
        var enabled = new HashSet<PreviewFeatures> { PreviewFeatures.PRE_TOOL_PLUGINS_2026 };

        Assert.That(PreviewVisibility.ALPHA.FilterPreviewFeatures(enabled), Is.Empty, "An alpha level must not keep a prototype switched on.");
    }

    [Test]
    public void ToolPluginsAreNotReleased()
    {
        Assert.That(PreviewFeatures.PRE_TOOL_PLUGINS_2026.IsReleased, Is.False);
    }

    [Test]
    public void ToolPluginsCountOnlyWhenSwitchedOn()
    {
        var settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
        var wasEnabledBefore = PreviewFeatures.PRE_TOOL_PLUGINS_2026.IsEnabled(settingsManager);

        settingsManager.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_TOOL_PLUGINS_2026);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(wasEnabledBefore, Is.False, "New settings must not switch tool plugins on.");
            Assert.That(PreviewFeatures.PRE_TOOL_PLUGINS_2026.IsEnabled(settingsManager), Is.True);
        }
    }

    [Test]
    public void ToolPluginsHaveADescription()
    {
        Assert.That(PreviewFeatures.PRE_TOOL_PLUGINS_2026.PreviewDescription, Does.StartWith("Tool plugins"), "The settings list the preview features by this text.");
    }
}