using AIStudio.Models.Live;
using AIStudio.Provider;
using AIStudio.Settings;

using Microsoft.Extensions.Logging;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks when AI Studio logs that the expert settings of a provider override the context window its model list states.
/// </summary>
/// <remarks>
/// The notice remembers what it logged for the whole run, so every test uses a provider ID of its own.
/// </remarks>
[TestFixture]
public sealed class ContextWindowOverrideNoticeTests
{
    private const string MODEL = "Qwen/Qwen3.8-27B-FP8";

    [Test]
    public void ALargerWindowThanTheProviderStatesIsAWarning()
    {
        var provider = Configured(262_144);

        Assert.That(ContextWindowOverrideNotice.LogOnceIfDifferent(provider, ModelListing.For(MODEL, 131_072)), Is.EqualTo(LogLevel.Warning), "Requests may fail once a conversation outgrows the window of the provider.");
    }

    [Test]
    public void ASmallerWindowThanTheProviderStatesIsAnInformation()
    {
        var provider = Configured(32_768);

        Assert.That(ContextWindowOverrideNotice.LogOnceIfDifferent(provider, ModelListing.For(MODEL, 131_072)), Is.EqualTo(LogLevel.Information), "A smaller window is usually on purpose.");
    }

    [Test]
    public void ADisagreementIsLoggedOncePerRun()
    {
        var provider = Configured(262_144);
        var listed = ModelListing.For(MODEL, 131_072);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ContextWindowOverrideNotice.LogOnceIfDifferent(provider, listed), Is.EqualTo(LogLevel.Warning));
            Assert.That(ContextWindowOverrideNotice.LogOnceIfDifferent(provider, listed), Is.Null, "The profile is asked for with every render.");
        }
    }

    [Test]
    public void AChangedWindowOfTheProviderIsLoggedAgain()
    {
        var provider = Configured(262_144);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ContextWindowOverrideNotice.LogOnceIfDifferent(provider, ModelListing.For(MODEL, 131_072)), Is.EqualTo(LogLevel.Warning));
            Assert.That(ContextWindowOverrideNotice.LogOnceIfDifferent(provider, ModelListing.For(MODEL, 65_536)), Is.EqualTo(LogLevel.Warning), "The operator lowered the window once more.");
        }
    }

    [Test]
    public void TheSameWindowIsNoDisagreement()
    {
        Assert.That(ContextWindowOverrideNotice.LogOnceIfDifferent(Configured(131_072), ModelListing.For(MODEL, 131_072)), Is.Null);
    }

    [Test]
    public void AProviderWhichStatesNoWindowIsNoDisagreement()
    {
        Assert.That(ContextWindowOverrideNotice.LogOnceIfDifferent(Configured(131_072), ModelListing.NOTHING), Is.Null);
    }

    [Test]
    public void ExpertSettingsWhichLeaveTheWindowOpenAreNoDisagreement()
    {
        var provider = new AIStudio.Settings.Provider(0, Guid.NewGuid().ToString(), "Test", LLMProviders.LITE_LLM, new Model(MODEL, null))
        {
            CapabilityOverrides = new() { FunctionCalling = true }
        };

        Assert.That(ContextWindowOverrideNotice.LogOnceIfDifferent(provider, ModelListing.For(MODEL, 131_072)), Is.Null);
    }

    [Test]
    public void TheExpertSettingsStillWin()
    {
        var provider = Configured(32_768);
        ListedModels.Shared.Report(provider.Id, [ModelListing.For(MODEL, 131_072)]);

        try
        {
            Assert.That(provider.GetModelProfile().Context.DefaultTokens, Is.EqualTo(32_768));
        }
        finally
        {
            ListedModels.Shared.Report(provider.Id, []);
        }
    }

    /// <summary>
    /// A provider of its own, whose expert settings set the window.
    /// </summary>
    private static AIStudio.Settings.Provider Configured(int contextWindowTokens) => new(0, Guid.NewGuid().ToString(), "Test", LLMProviders.LITE_LLM, new Model(MODEL, null))
    {
        CapabilityOverrides = new() { ContextWindowTokens = contextWindowTokens }
    };
}