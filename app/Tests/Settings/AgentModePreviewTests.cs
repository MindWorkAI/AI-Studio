using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;

using Microsoft.Extensions.Logging.Abstractions;

using ComponentKind = AIStudio.Tools.Components;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks that the agent team stays a prototype which nobody sees unless they ask for it.
/// </summary>
/// <remarks>
/// The agent team arrives over a long series of pull requests. Until then, only people who allow prototypes
/// and switch the feature on may find it; raising its level is a decision of its own.
/// </remarks>
[TestFixture]
public sealed class AgentModePreviewTests
{
    [TestCase(PreviewVisibility.PROTOTYPE)]
    [TestCase(PreviewVisibility.EXPERIMENTAL)]
    public void PrototypesOfferTheAgentTeam(PreviewVisibility visibility)
    {
        Assert.That(visibility.GetPreviewFeatures(), Does.Contain(PreviewFeatures.PRE_AGENT_MODE_2027));
    }

    [TestCase(PreviewVisibility.NONE)]
    [TestCase(PreviewVisibility.RELEASE_CANDIDATE)]
    [TestCase(PreviewVisibility.BETA)]
    [TestCase(PreviewVisibility.ALPHA)]
    public void LowerLevelsDoNotOfferTheAgentTeam(PreviewVisibility visibility)
    {
        Assert.That(visibility.GetPreviewFeatures(), Does.Not.Contain(PreviewFeatures.PRE_AGENT_MODE_2027));
    }

    [Test]
    public void TheAgentTeamCountsOnlyWhenSwitchedOn()
    {
        var settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
        var wasEnabledBefore = PreviewFeatures.PRE_AGENT_MODE_2027.IsEnabled(settingsManager);

        settingsManager.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_AGENT_MODE_2027);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PreviewFeatures.PRE_AGENT_MODE_2027.IsReleased, Is.False);
            Assert.That(wasEnabledBefore, Is.False, "New settings must not switch the prototype on.");
            Assert.That(PreviewFeatures.PRE_AGENT_MODE_2027.IsEnabled(settingsManager), Is.True);
        }
    }

    [Test]
    public void TheAgentTeamHasADescription()
    {
        Assert.That(PreviewFeatures.PRE_AGENT_MODE_2027.PreviewDescription, Does.StartWith("Agent Team"), "The settings list the preview features by this text.");
    }

    [Test]
    public void TheComponentBelongsToThePreviewAndShowsUpNowhereElse()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ComponentKind.AGENT_MODE.RequiredPreviewFeature, Is.EqualTo(PreviewFeatures.PRE_AGENT_MODE_2027));
            Assert.That(ComponentKind.AGENT_MODE.AllowSendTo, Is.False, "Nobody could take the content in, and the menu would show the agent team to everybody.");
            Assert.That(ComponentKind.AGENT_MODE.HasSingleSessionSlot, Is.False, "Several tasks may run at the same time.");
            Assert.That(ComponentKind.AGENT_MODE.Name, Is.EqualTo("Agent Team"));
        }
    }
}