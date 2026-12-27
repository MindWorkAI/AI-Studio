using AIStudio.Models;
using AIStudio.Models.Registry;
using AIStudio.Provider;
using AIStudio.Settings;

namespace AIStudio.Tests.Models;

/// <summary>
/// Checks what the rules say about how many strict tools, and which, a request may offer.
/// </summary>
/// <remarks>
/// Only Anthropic states such limits, and its version number decides about them rather than the
/// release: Claude Fable 5.2 came out after Claude Opus 5.5 and still has the tight ones. A model
/// with the wrong limits either refuses the request, or loses strict mode for no reason.
/// </remarks>
[TestFixture]
public sealed class StrictToolLimitRuleTests
{
    private static readonly StrictToolLimits UP_TO_5_5 = new(20, 24, 16);

    private static readonly StrictToolLimits AFTER_5_5 = new(256, null, null);

    [TestCase("claude-3-7-sonnet-latest")]
    [TestCase("claude-haiku-4-5-20251001")]
    [TestCase("claude-opus-4-8")]
    [TestCase("claude-sonnet-5")]
    [TestCase("claude-opus-5")]
    [TestCase("claude-opus-5-5")]
    [TestCase("claude-sonnet-5-5")]
    [TestCase("claude-haiku-5-5")]
    [TestCase("claude-fable-5-2")]
    [TestCase("claude-mythos-5-2")]
    [TestCase("claude-mythos-preview")]
    public void AClaudeUpToVersion55HasTheTightLimits(string modelId)
    {
        var limits = LLMProviders.ANTHROPIC.GetModelProfile(new Model(modelId, null)).StrictTools;

        Assert.That(limits, Is.EqualTo(UP_TO_5_5));
    }

    [TestCase("claude-opus-5-6")]
    [TestCase("claude-sonnet-5-6")]
    public void AClaudeAfterVersion55OnlyLimitsTheNumberOfTools(string modelId)
    {
        var profile = LLMProviders.ANTHROPIC.GetModelProfile(new Model(modelId, null));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(profile.StrictTools, Is.EqualTo(AFTER_5_5));
            Assert.That(profile.Context.DefaultTokens, Is.EqualTo(1_000_000), "Everything else stays as its generation states it.");
        }
    }

    [Test]
    public void AClaudeNobodyWroteARuleForGetsTheTightLimits()
    {
        //
        // A request beyond the limits fails, while a tool without strict mode still works. So the
        // tight limits are the safe assumption about a model which came out after the last rule.
        //
        var limits = LLMProviders.ANTHROPIC.GetModelProfile(new Model("claude-something-9", null)).StrictTools;

        Assert.That(limits, Is.EqualTo(UP_TO_5_5));
    }

    [Test]
    public void AModelOfAnotherVendorHasNoLimits()
    {
        var limits = ModelRegistry.Shared.Profile(LLMProviders.OPEN_AI, "gpt-5.1").StrictTools;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(limits.IsKnown, Is.False);
            Assert.That(limits, Is.EqualTo(StrictToolLimits.UNKNOWN));
        }
    }
}