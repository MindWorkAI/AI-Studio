using AIStudio.Tools;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks that no text closes the code block which holds it.
/// </summary>
[TestFixture]
public sealed class MarkdownFenceTests
{
    [TestCase("no fence at all", "```")]
    [TestCase("some `code` here", "```")]
    [TestCase("```\ncode\n```", "````")]
    [TestCase("ends with ``````", "```````")]
    [TestCase("", "```")]
    public void TheFenceIsLongerThanEveryRunOfBackticks(string text, string expected) => Assert.That(MarkdownFence.Around([text]), Is.EqualTo(expected));

    [Test]
    public void EveryTextOfTheBlockCounts() => Assert.That(MarkdownFence.Around(["`", "`````", "```"]), Is.EqualTo("``````"));

    [Test]
    public void ABlockWithoutTextsHasTheShortestFence() => Assert.That(MarkdownFence.Around([]), Is.EqualTo("```"));
}