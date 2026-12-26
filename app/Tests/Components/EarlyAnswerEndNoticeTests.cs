using AIStudio.Components;
using AIStudio.Provider;

using static AIStudio.Tests.Components.AppComponentRenderer;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks what the user reads below an answer which its provider ended early.
/// </summary>
[TestFixture]
public sealed class EarlyAnswerEndNoticeTests
{
    private const string TOOLS_DID_NOT_RUN = "AI Studio did not run the tools which the AI requested last.";

    private AppComponentRenderer renderer = null!;

    [OneTimeSetUp]
    public void CreateRenderer() => this.renderer = new();

    [OneTimeTearDown]
    public async Task DisposeRendererAsync() => await this.renderer.DisposeAsync();

    [TestCase(EarlyAnswerEndReason.OUTPUT_LIMIT, true, "This answer is incomplete, because it reached the maximum length of an answer.")]
    [TestCase(EarlyAnswerEndReason.OUTPUT_LIMIT, false, "before it wrote anything")]
    [TestCase(EarlyAnswerEndReason.CONTEXT_WINDOW, true, "This answer is incomplete, because the conversation fills the context window of the model.")]
    [TestCase(EarlyAnswerEndReason.CONTEXT_WINDOW, false, "The AI could not answer")]
    [TestCase(EarlyAnswerEndReason.REFUSAL, false, "The AI declined to answer.")]
    [TestCase(EarlyAnswerEndReason.CONTENT_FILTER, true, "The content filter of the provider stopped this answer.")]
    [TestCase(EarlyAnswerEndReason.OTHER, true, "The provider ended this answer early")]
    public async Task EachReasonIsExplained(EarlyAnswerEndReason reason, bool hasText, string expected)
    {
        var text = TextOf(await this.RenderAsync(EarlyAnswerEnd.Of(reason, "reason"), hasText));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain(expected));
            Assert.That(text, Does.Not.Contain(TOOLS_DID_NOT_RUN));
            Assert.That(text, Does.Not.Contain("gives this reason"), "This provider explained nothing.");
        }
    }

    [Test]
    public async Task ToolsWhichDidNotRunAreMentioned()
    {
        var text = TextOf(await this.RenderAsync(EarlyAnswerEnd.Of(EarlyAnswerEndReason.OUTPUT_LIMIT, "length") with { LeftOutToolCalls = true }, hasText: true));

        Assert.That(text, Does.Contain(TOOLS_DID_NOT_RUN));
    }

    [Test]
    public async Task TheExplanationOfTheProviderIsPlainText()
    {
        var html = await this.RenderAsync(EarlyAnswerEnd.Of(EarlyAnswerEndReason.REFUSAL, "refusal", "See **this** <img src=\"https://attacker.example/x.png\">, ä ß 日本."), hasText: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(html, Does.Not.Contain("<img"), "Whatever a provider writes there loads nothing.");
            Assert.That(html, Does.Contain("**this**"));
        }
    }

    [TestCase(EarlyAnswerEndReason.OUTPUT_LIMIT, true, "mud-alert-outlined-warning")]
    [TestCase(EarlyAnswerEndReason.OUTPUT_LIMIT, false, "mud-alert-outlined-error")]
    [TestCase(EarlyAnswerEndReason.REFUSAL, true, "mud-alert-outlined-error")]
    public async Task TheColorTellsWhetherThereIsAnAnswer(EarlyAnswerEndReason reason, bool hasText, string expectedClass)
    {
        var html = await this.RenderAsync(EarlyAnswerEnd.Of(reason, "reason"), hasText);

        Assert.That(html, Does.Contain(expectedClass));
    }

    private Task<string> RenderAsync(EarlyAnswerEnd earlyEnd, bool hasText) => this.renderer.RenderAsync<EarlyAnswerEndNotice>(new()
    {
        [nameof(EarlyAnswerEndNotice.EarlyEnd)] = earlyEnd,
        [nameof(EarlyAnswerEndNotice.HasText)] = hasText,
    });
}