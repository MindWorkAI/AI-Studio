using AIStudio.Models;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks how much the tools may contribute to an answer, depending on the model.
/// </summary>
[TestFixture]
public sealed class ToolCallLimitsTests
{
    private static readonly Model CHAT_MODEL = new("model-of-a-test", "Model of a test");

    [TestCase(8_192, 300_000)]
    [TestCase(128_000, 300_000)]
    [TestCase(200_000, 300_000)]
    [TestCase(200_002, 300_003)]
    [TestCase(256_000, 384_000)]
    [TestCase(400_000, 600_000)]
    [TestCase(1_000_000, 1_000_000)]
    [TestCase(int.MaxValue, 1_000_000)]
    public void TheResultsMayFillHalfOfALargeWindow(int contextWindowTokens, long expectedCharacters)
    {
        Assert.That(ToolCallLimits.MaxResultCharactersFor(ContextWindow.Of(contextWindowTokens)), Is.EqualTo(expectedCharacters));
    }

    [Test]
    public void AnUnknownWindowKeepsTheDefault()
    {
        Assert.That(ToolCallLimits.MaxResultCharactersFor(ContextWindow.UNKNOWN), Is.EqualTo(ToolSelectionRules.DEFAULT_MAX_TOOL_RESULT_CHARACTERS));
    }

    [Test]
    public void WhatAnOperatorCouldRaiseTheWindowToDoesNotCount()
    {
        Assert.That(ToolCallLimits.MaxResultCharactersFor(ContextWindow.Of(128_000, 1_000_000)), Is.EqualTo(ToolSelectionRules.DEFAULT_MAX_TOOL_RESULT_CHARACTERS), "Nobody said that the operator raised it.");
    }

    [Test]
    public void TheWindowOfTheExpertSettingsCounts()
    {
        var provider = AIStudio.Settings.Provider.NONE with
        {
            UsedLLMProvider = LLMProviders.SELF_HOSTED,
            IsSelfHosted = true,
            Model = CHAT_MODEL,
            CapabilityOverrides = new() { ContextWindowTokens = 400_000 },
        };

        Assert.That(ToolCallLimits.From(CreateSettings(), provider).MaxResultCharacters, Is.EqualTo(600_000));
    }

    [Test]
    public void WithoutAProviderTheDefaultsApply()
    {
        Assert.That(ToolCallLimits.From(CreateSettings(), AIStudio.Settings.Provider.NONE), Is.EqualTo(ToolCallLimits.DEFAULT));
    }

    private static SettingsManager CreateSettings() => new(NullLogger<SettingsManager>.Instance, null!);
}