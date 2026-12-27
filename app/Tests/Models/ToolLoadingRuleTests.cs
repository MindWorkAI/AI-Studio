using AIStudio.Models;
using AIStudio.Provider;
using AIStudio.Settings;

namespace AIStudio.Tests.Models;

/// <summary>
/// Checks what the rules say about how a model gets a further tool in the middle of an answer.
/// </summary>
/// <remarks>
/// A wrong answer costs more than it seems: the newer Claude models refuse a request whose list of tools changed, the
/// newer GPT models forget what they thought, and an older model does not know the other ways at all.
/// </remarks>
[TestFixture]
public sealed class ToolLoadingRuleTests
{
    [TestCase("claude-haiku-4-5-20251001")]
    [TestCase("claude-opus-4-5-20251101")]
    [TestCase("claude-sonnet-4-5")]
    [TestCase("claude-sonnet-4-6")]
    [TestCase("claude-opus-4-8")]
    [TestCase("claude-opus-5")]
    [TestCase("claude-opus-5-6")]
    [TestCase("claude-sonnet-5-6")]
    [TestCase("claude-haiku-5-5")]
    [TestCase("claude-fable-5-2")]
    [TestCase("claude-mythos-5-2")]
    [TestCase("claude-something-9")]
    public void AClaudeFromVersion45OnKnowsDeferredTools(string modelId) => Assert.That(Of(LLMProviders.ANTHROPIC, modelId), Is.EqualTo(ToolLoading.DEFERRED_TOOLS));

    [TestCase("claude-3-opus-latest")]
    [TestCase("claude-3-5-haiku-latest")]
    [TestCase("claude-3-7-sonnet-latest")]
    [TestCase("claude-opus-4-0")]
    [TestCase("claude-opus-4-1-20250805")]
    [TestCase("claude-sonnet-4-0")]
    [TestCase("claude-sonnet-4-20250514")]
    public void AnOlderClaudeGetsAFurtherToolInTheList(string modelId) => Assert.That(Of(LLMProviders.ANTHROPIC, modelId), Is.EqualTo(ToolLoading.TOOL_LIST));

    [TestCase("gpt-5.4")]
    [TestCase("gpt-5.5")]
    [TestCase("gpt-5.6")]
    [TestCase("gpt-6-astra")]
    [TestCase("gpt-6-sol")]
    [TestCase("gpt-6.1-terra")]
    [TestCase("gpt-6.2-sol")]
    [TestCase("gpt-6.3-astra")]
    public void ANewerGptGetsAFurtherToolWithAnItemOfTheConversation(string modelId) => Assert.That(Of(LLMProviders.OPEN_AI, modelId), Is.EqualTo(ToolLoading.INPUT_ITEM));

    [TestCase("gpt-4o")]
    [TestCase("gpt-5")]
    [TestCase("gpt-5.2")]
    [TestCase("o3")]
    public void NoRuleSaysAnythingAboutAnOlderGpt(string modelId) => Assert.That(Of(LLMProviders.OPEN_AI, modelId), Is.EqualTo(ToolLoading.UNKNOWN));

    private static ToolLoading Of(LLMProviders provider, string modelId) => provider.GetModelProfile(new Model(modelId, null)).ToolLoading;
}