using AIStudio.Models;
using AIStudio.Tools.ToolCallingSystem.ToolSearch;

namespace AIStudio.Tests.Tools.ToolCalling.ToolSearch;

/// <summary>
/// Checks how many tokens the tools may take before the model has to search them.
/// </summary>
[TestFixture]
public sealed class ToolSearchRulesTests
{
    [TestCase(8_000, 800)]
    [TestCase(32_768, 3_276)]
    [TestCase(100_000, 10_000)]
    [TestCase(200_000, 10_000)]
    [TestCase(1_050_000, 10_000)]
    public void TheToolsMayTakeATenthOfTheContextWindowUpToALimit(int contextWindow, int expectedThreshold)
    {
        Assert.That(ToolSearchRules.GetThreshold(ContextWindow.Of(contextWindow)), Is.EqualTo(expectedThreshold));
    }

    [Test]
    public void AnUnknownContextWindowCountsAsASmallOne()
    {
        Assert.That(ToolSearchRules.GetThreshold(ContextWindow.UNKNOWN), Is.EqualTo(3_000));
    }
}