using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks the assistants which ask once before they work in the background, and how each of them asks.
/// </summary>
/// <remarks>
/// When the user switches off allowances beforehand, the tool settings warn about these assistants by their
/// entries, and the assistants ask with the options of their entries. An assistant missing here would lose its
/// tools without a warning; an entry which says the wrong thing would warn about something else than happens.
/// The components are written out in full: from this namespace, the short name finds a namespace first.
/// </remarks>
[TestFixture]
public sealed class ToolRunConsentAssistantsTests
{
    [Test]
    public void TheBeyondFactsLabDoesNotStartWithoutItsTools()
    {
        var lab = ToolRunConsentAssistants.BEYOND_FACTS_LAB;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(lab.Component, Is.EqualTo(AIStudio.Tools.Components.BEYOND_FACTS_LAB_ASSISTANT));
            Assert.That(lab.MayRunWithoutTools, Is.False);
            Assert.That(lab.Options.MayRunWithoutTools, Is.False);
        }
    }

    [TestCase(AIStudio.Tools.Components.BATCH_PROCESSING_ASSISTANT)]
    [TestCase(AIStudio.Tools.Components.SWOT_ANALYSIS_ASSISTANT)]
    [TestCase(AIStudio.Tools.Components.SLIDE_BUILDER_ASSISTANT)]
    public void AnAssistantWhichAlsoWorksWithoutItsToolsRunsWithoutThem(AIStudio.Tools.Components component)
    {
        var assistant = ToolRunConsentAssistants.Find(component);
        Assert.That(assistant, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(assistant!.MayRunWithoutTools, Is.True);
            Assert.That(assistant.Options.MayRunWithoutTools, Is.True);
        }
    }

    [Test]
    public void TheWarningNamesEachAssistantOnce()
    {
        var components = ToolRunConsentAssistants.ALL.Select(assistant => assistant.Component).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(components, Is.Unique);
            Assert.That(components, Is.EquivalentTo(new[]
            {
                AIStudio.Tools.Components.BEYOND_FACTS_LAB_ASSISTANT,
                AIStudio.Tools.Components.BATCH_PROCESSING_ASSISTANT,
                AIStudio.Tools.Components.SWOT_ANALYSIS_ASSISTANT,
                AIStudio.Tools.Components.SLIDE_BUILDER_ASSISTANT,
            }));
        }
    }

    [Test]
    public void AnAssistantWhichNeverAsksHasNoEntry() => Assert.That(ToolRunConsentAssistants.Find(AIStudio.Tools.Components.TRANSLATION_ASSISTANT), Is.Null);

    [Test]
    public void TheOptionsOfAnEntryLeaveTheRestToTheCaller()
    {
        var options = ToolRunConsentAssistants.SWOT_ANALYSIS.Options;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(options.Explanation, Is.Empty);
            Assert.That(options.MayCancel, Is.True);
        }
    }
}