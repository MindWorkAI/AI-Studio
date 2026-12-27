using AIStudio.Provider;

namespace AIStudio.Tests.Provider;

/// <summary>
/// Checks how AI Studio finds out whether a provider still offers the selected model.
/// </summary>
/// <remarks>
/// The answer decides whether a request goes out at all, and whether the provider settings show a hint.
/// </remarks>
[TestFixture]
public sealed class ModelExtensionsTests
{
    private static readonly Model[] REPORTED_MODELS =
    [
        new("claude-opus-5-6", "Claude Opus 5.6"),
        new("claude-haiku-5-5", "Claude Haiku 5.5"),
    ];

    [TestCase("claude-opus-5-6", TestName = "The same ID")]
    [TestCase("Claude-Opus-5-6", TestName = "Another casing")]
    [TestCase(" claude-opus-5-6 ", TestName = "White space around the ID")]
    public void AReportedModelIsFound(string modelId)
    {
        Assert.That(REPORTED_MODELS.ContainsModel(new Model(modelId, null)), Is.True);
    }

    [TestCase("claude-3-opus-latest", TestName = "A retired model")]
    [TestCase("claude-opus-5", TestName = "The beginning of another ID")]
    [TestCase("", TestName = "An empty ID")]
    [TestCase("  ", TestName = "Only white space")]
    public void AModelWhichWasNotReportedIsNotFound(string modelId)
    {
        Assert.That(REPORTED_MODELS.ContainsModel(new Model(modelId, "Claude Opus 5.6")), Is.False);
    }

    [Test]
    public void NoModelSelectedIsNotFound()
    {
        // Neither the selection nor an entry of the list has an ID here, which makes them no match:
        Assert.That(new Model[] { default }.ContainsModel(default), Is.False);
    }

    [Test]
    public void AnEntryWithoutAnIdIsSkipped()
    {
        Assert.That(new[] { default, REPORTED_MODELS[0] }.ContainsModel(REPORTED_MODELS[0]), Is.True);
    }

    [Test]
    public void AnEmptyListContainsNoModel()
    {
        Assert.That(Array.Empty<Model>().ContainsModel(REPORTED_MODELS[0]), Is.False);
    }
}