using AIStudio.Agents.Harnesses;
using AIStudio.Agents.Sessions;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Pauses;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services;

using Lua;
using Lua.Standard;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using ComponentKind = AIStudio.Tools.Components;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks the settings of the agent team: their defaults, their limits, and what an organization sets through a
/// configuration plugin.
/// </summary>
/// <remarks>
/// The plugins run for real, so that the limits PluginConfiguration applies count. The settings are reached through
/// Program.SERVICE_PROVIDER, and the managed state of each setting is static, which is why this fixture does not run
/// alongside others.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class AgentModeSettingsTests
{
    private const string FAST_PROVIDER_ID = "e2f4bebe-1a3a-4f98-bbb9-e40e0b9daa14";
    private const string STRONG_PROVIDER_ID = "0c0b8f5d-7e0c-4f0f-8d2f-6a4b1f3c9e77";

    private static readonly AgentRoleId RESEARCH = new("research");
    private static readonly AgentRoleId REVIEW = new("review");

    private RustService rustService = null!;
    private SettingsManager settingsManager = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;

    private DataAgentMode Settings => this.settingsManager.ConfigurationData.AgentMode;

    [SetUp]
    public void CreateSettings()
    {
        // Creating the settings data registers every managed setting:
        this.rustService = new RustService("1", "unused");
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService);

        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(this.settingsManager).AddSingleton(this.rustService).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;
    }

    [TearDown]
    public void RestoreApplicationState()
    {
        // The managed state of a setting outlives this fixture, so we release what the plugin took over:
        ManagedConfiguration.CleanupLeftOverManagedConfigurations([], new HashSet<Guid>());

        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        this.serviceProvider.Dispose();
        this.rustService.Dispose();
    }

    [Test]
    public void TheDefaultsLieWithinTheirLimits()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Settings.DefaultHarnessId, Is.EqualTo("business_team"));
            Assert.That(this.Settings.MinimumProviderConfidence, Is.EqualTo(ConfidenceLevel.NONE));
            Assert.That(this.Settings.BudgetLevel, Is.EqualTo(AgentBudgetLevel.SMALL));
            Assert.That(this.Settings.EffectiveMaximumTokens, Is.EqualTo(50_000_000));
            Assert.That(this.Settings.EffectiveMaximumActiveMinutes, Is.EqualTo(24 * 60));
            Assert.That(this.Settings.EffectiveMaximumSubAgents, Is.EqualTo(200));
            Assert.That(this.Settings.EffectiveMaximumParallelRuns, Is.EqualTo(3));
            Assert.That(this.Settings.EffectiveMaximumProviderWait, Is.EqualTo(TimeSpan.FromHours(4)));
            Assert.That(this.Settings.EffectivePauseRange, Is.EqualTo(PauseRange.NONE));
            Assert.That(this.Settings.AllowAdditionalSearchRequests, Is.True);
            Assert.That(this.Settings.AlwaysShowMoreSettings, Is.False);
        }
    }

    [Test]
    public void NumbersBeyondTheirLimitsAreMovedBack()
    {
        this.Settings.MaximumTokensPerSession = long.MaxValue;
        this.Settings.MaximumActiveMinutesPerSession = -5;
        this.Settings.MaximumSubAgentsPerSession = 0;
        this.Settings.MaximumParallelRuns = 500;
        this.Settings.MaximumProviderWaitMinutes = -1;
        this.Settings.MinimumPauseBetweenStepsSeconds = 20;
        this.Settings.MaximumPauseBetweenStepsSeconds = 5;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Settings.EffectiveMaximumTokens, Is.EqualTo(1_000_000_000));
            Assert.That(this.Settings.EffectiveMaximumActiveMinutes, Is.EqualTo(10));
            Assert.That(this.Settings.EffectiveMaximumSubAgents, Is.EqualTo(1));
            Assert.That(this.Settings.EffectiveMaximumParallelRuns, Is.EqualTo(10));
            Assert.That(this.Settings.EffectiveMaximumProviderWait, Is.EqualTo(TimeSpan.Zero));
            Assert.That(this.Settings.EffectivePauseRange, Is.EqualTo(new PauseRange(20, 20)));
        }
    }

    [Test]
    public async Task AnOrganizationLocksWhatItConfigures()
    {
        using var plugin = await this.RunPluginAsync("""
            CONFIG["SETTINGS"]["DataAgentMode.MaximumTokensPerSession"] = 1000000
            CONFIG["SETTINGS"]["DataAgentMode.MinimumProviderConfidence"] = "MEDIUM"
            CONFIG["SETTINGS"]["DataAgentMode.AllowAdditionalSearchRequests"] = false
            """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Settings.EffectiveMaximumTokens, Is.EqualTo(1_000_000));
            Assert.That(this.Settings.AllowAdditionalSearchRequests, Is.False);
            Assert.That(ManagedConfiguration.TryGet(x => x.AgentMode, x => x.MaximumTokensPerSession, out var meta) && meta.IsLocked, Is.True);
            Assert.That(this.settingsManager.GetMinimumConfidenceLevel(ComponentKind.AGENT_MODE), Is.EqualTo(ConfidenceLevel.MEDIUM), "The minimum counts wherever the app asks for the agent team.");
        }
    }

    [TestCase("MaximumTokensPerSession", "99999")]
    [TestCase("MaximumTokensPerSession", "1000000001")]
    [TestCase("MaximumActiveMinutesPerSession", "9")]
    [TestCase("MaximumActiveMinutesPerSession", "10081")]
    [TestCase("MaximumSubAgentsPerSession", "0")]
    [TestCase("MaximumSubAgentsPerSession", "1001")]
    [TestCase("MaximumParallelRuns", "0")]
    [TestCase("MaximumParallelRuns", "11")]
    [TestCase("MinimumPauseBetweenStepsSeconds", "301")]
    [TestCase("MaximumPauseBetweenStepsSeconds", "-1")]
    [TestCase("MaximumProviderWaitMinutes", "1441")]
    [TestCase("BudgetLevel", "\"HUGE\"")]
    public async Task AValueBeyondItsLimitsIsIgnored(string setting, string value)
    {
        using var plugin = await this.RunPluginAsync($"""CONFIG["SETTINGS"]["DataAgentMode.{setting}"] = {value}""");

        Assert.That(ManagedConfiguration.RegisteredSettings.Single(registered => registered.SettingName == $"DataAgentMode.{setting}").IsLocked, Is.False);
    }

    [Test]
    public async Task AnUnknownConfidenceLevelCountsAsTheStrictest()
    {
        using var plugin = await this.RunPluginAsync("""CONFIG["SETTINGS"]["DataAgentMode.MinimumProviderConfidence"] = "HIHG" """);

        Assert.That(this.Settings.MinimumProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
    }

    [Test]
    public async Task TheProviderTheOrganizationFixedWorksForTheRole()
    {
        this.AddProviders();
        this.Settings.UserProviderByRole["business_team"] = STRONG_PROVIDER_ID;
        using var plugin = await this.RunPluginAsync($$"""CONFIG["SETTINGS"]["DataAgentMode.ProviderByRole"] = { ["business_team.research"] = "{{FAST_PROVIDER_ID.ToUpperInvariant()}}" }""");

        var resolver = new AgentRoleProviderResolver(this.settingsManager);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(resolver.Resolve(AgentHarnessId.BUSINESS_TEAM, RESEARCH, STRONG_PROVIDER_ID).Id, Is.EqualTo(FAST_PROVIDER_ID));
            Assert.That(resolver.Resolve(AgentHarnessId.BUSINESS_TEAM, REVIEW).Id, Is.EqualTo(STRONG_PROVIDER_ID), "The organization left the other roles to the user.");
        }
    }

    [Test]
    public async Task TheUserMayChangeWhatTheOrganizationOnlyPresets()
    {
        this.AddProviders();
        this.Settings.UserProviderByRole["business_team.research"] = STRONG_PROVIDER_ID;
        using var plugin = await this.RunPluginAsync($$"""
            CONFIG["SETTINGS"]["DataAgentMode.ProviderByRole"] = { ["business_team"] = "{{FAST_PROVIDER_ID}}" }
            CONFIG["SETTINGS"]["DataAgentMode.ProviderByRole.AllowUserOverride"] = true
            """);

        var resolver = new AgentRoleProviderResolver(this.settingsManager);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(resolver.Resolve(AgentHarnessId.BUSINESS_TEAM, RESEARCH).Id, Is.EqualTo(STRONG_PROVIDER_ID));
            Assert.That(resolver.Resolve(AgentHarnessId.BUSINESS_TEAM, REVIEW).Id, Is.EqualTo(FAST_PROVIDER_ID));
        }
    }

    [Test]
    public void AProviderWhichMayNotWorkIsPassedOver()
    {
        this.AddProviders();
        this.settingsManager.ConfigurationData.App.PreselectedProvider = STRONG_PROVIDER_ID;
        this.Settings.UserProviderByRole["business_team"] = FAST_PROVIDER_ID;
        var resolver = new AgentRoleProviderResolver(this.settingsManager);
        var beforehand = resolver.Resolve(AgentHarnessId.BUSINESS_TEAM, REVIEW).Id;
        this.settingsManager.ConfigurationData.App.ProhibitedProviders.Add(LLMProviders.OPEN_AI);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(beforehand, Is.EqualTo(FAST_PROVIDER_ID));
            Assert.That(resolver.Resolve(AgentHarnessId.BUSINESS_TEAM, REVIEW).Id, Is.EqualTo(STRONG_PROVIDER_ID));
            Assert.That(resolver.Resolve(AgentHarnessId.BUSINESS_TEAM, REVIEW, "gone").Id, Is.EqualTo(STRONG_PROVIDER_ID));
        }
    }

    [Test]
    public async Task EntriesWhichCanNeverApplyAreNamed()
    {
        var state = LuaState.Create();
        state.OpenBasicLibrary();
        await state.DoStringAsync($$"""
            SETTINGS = {}
            SETTINGS["DataAgentMode.ProviderByRole"] = {
                ["business_team"] = "{{FAST_PROVIDER_ID}}",
                ["a_team_of_a_plugin.some_role"] = "{{FAST_PROVIDER_ID}}",
                ["Business Team"] = "{{FAST_PROVIDER_ID}}",
                ["business_team.research.web"] = "{{FAST_PROVIDER_ID}}",
                ["business_team.review"] = "the fast one",
                [7] = "{{FAST_PROVIDER_ID}}"
            }
            """);

        Assert.That(PluginConfiguration.GetInvalidAgentRoleProviders(state.Environment["SETTINGS"].Read<LuaTable>()), Is.EquivalentTo(new[] { "Business Team", "business_team.research.web", "business_team.review", "7" }));
    }

    private void AddProviders()
    {
        var providers = this.settingsManager.ConfigurationData.Providers;
        providers.Add(new(1, FAST_PROVIDER_ID, "Fast", LLMProviders.OPEN_AI, new Model("test-model", null)));
        providers.Add(new(2, STRONG_PROVIDER_ID, "Strong", LLMProviders.SELF_HOSTED, new Model("test-model", null), IsSelfHosted: true));
    }

    private async Task<PluginBase> RunPluginAsync(string settings)
    {
        var plugin = await PluginFactory.Load(null, $$"""
            ID = "3f5a9c1e-6b72-4d08-9a4f-1c7e2b8d5f60"
            NAME = "Configuration for the tests"
            DESCRIPTION = "A configuration plugin which configures the agent team."
            VERSION = "1.0.0"
            TYPE = "CONFIGURATION"
            AUTHORS = {"MindWork AI"}
            SUPPORT_CONTACT = "MindWork AI"
            SOURCE_URL = "https://github.com/MindWorkAI/AI-Studio"
            CATEGORIES = {"CORE"}
            TARGET_GROUPS = {"EVERYONE"}
            IS_MAINTAINED = true
            DEPRECATION_MESSAGE = ""
            CONFIG = {}
            CONFIG["SETTINGS"] = {}
            {{settings}}
            """);

        if (plugin is not PluginConfiguration { IsValid: true } configuration)
            throw new InvalidOperationException($"The code of this test did not produce a valid configuration plugin: {string.Join(' ', plugin.Issues)}");

        await configuration.InitializeAsync(false);
        return configuration;
    }
}