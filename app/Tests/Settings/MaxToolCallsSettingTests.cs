using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.ToolCallingSystem;

using Lua;
using Lua.Standard;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks how many tool calls an answer may have, as the user or an organization set it.
/// </summary>
/// <remarks>
/// The settings are reached through Program.SERVICE_PROVIDER, as in the app, because a managed setting writes its
/// value and its lock there. A number of a plugin passes the range check of DataTools, as in PluginConfiguration.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class MaxToolCallsSettingTests
{
    private static readonly Guid PLUGIN_ID = Guid.Parse("c2f0a7d5-31be-4c86-9a54-7d18e6b3f902");

    private SettingsManager settingsManager = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;

    [SetUp]
    public void CreateSettings()
    {
        // Creating the settings data registers every managed setting:
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);

        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(this.settingsManager).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;
    }

    [TearDown]
    public void RestoreApplicationState()
    {
        // The managed state of a setting outlives this fixture, so we release what the plugin took over:
        ManagedConfiguration.CleanupLeftOverManagedConfigurations([], new HashSet<Guid>());

        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        this.serviceProvider.Dispose();
    }

    [Test]
    public void TheDefaultIsWithinTheSupportedRange()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(new DataTools().MaxToolCalls, Is.EqualTo(ToolSelectionRules.DEFAULT_MAX_TOOL_CALLS));
            Assert.That(ToolCallLimits.MaxToolCallsOf(this.settingsManager), Is.EqualTo(ToolSelectionRules.DEFAULT_MAX_TOOL_CALLS));
        }
    }

    [TestCase(int.MinValue, 5)]
    [TestCase(0, 5)]
    [TestCase(5, 5)]
    [TestCase(42, 42)]
    [TestCase(100, 100)]
    [TestCase(int.MaxValue, 100)]
    public void ANumberOutsideTheRangeCountsAsTheNearestOne(int configured, int expected)
    {
        this.settingsManager.ConfigurationData.Tools.MaxToolCalls = configured;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ToolCallLimits.MaxToolCallsOf(this.settingsManager), Is.EqualTo(expected));
            Assert.That(ToolCallLimits.From(this.settingsManager, AIStudio.Settings.Provider.NONE).MaxToolCalls, Is.EqualTo(expected), "A request gets the same number.");
        }
    }

    [Test]
    public async Task APluginLocksTheNumberByDefault()
    {
        var isLocked = await this.ApplyPluginAsync("""SETTINGS["DataTools.MaxToolCalls"] = 50""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ToolCallLimits.MaxToolCallsOf(this.settingsManager), Is.EqualTo(50));
            Assert.That(isLocked, Is.True, "Without AllowUserOverride, the organization locks the number.");
        }
    }

    [Test]
    public async Task APluginMayLeaveTheNumberToTheUser()
    {
        var isLocked = await this.ApplyPluginAsync("""
                                                   SETTINGS["DataTools.MaxToolCalls"] = 50
                                                   SETTINGS["DataTools.MaxToolCalls.AllowUserOverride"] = true
                                                   """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ToolCallLimits.MaxToolCallsOf(this.settingsManager), Is.EqualTo(50));
            Assert.That(isLocked, Is.False, "With AllowUserOverride, the number is a default of the organization which the user may change.");
        }
    }

    [TestCase(4, false)]
    [TestCase(101, false)]
    [TestCase(500, true)]
    public async Task ANumberOfAPluginOutsideTheRangeIsRejected(int calls, bool allowsUserOverride)
    {
        this.settingsManager.ConfigurationData.Tools.MaxToolCalls = 20;
        var isLocked = await this.ApplyPluginAsync($"""
                                                    SETTINGS["DataTools.MaxToolCalls"] = {calls}
                                                    SETTINGS["DataTools.MaxToolCalls.AllowUserOverride"] = {(allowsUserOverride ? "true" : "false")}
                                                    """, isAccepted: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.settingsManager.ConfigurationData.Tools.MaxToolCalls, Is.EqualTo(20), "A rejected number leaves the choice of the user untouched.");
            Assert.That(isLocked, Is.False, "A rejected number locks nothing.");
            Assert.That(this.settingsManager.ConfigurationData.ManagedEditableDefaults, Is.Empty, "A rejected number is no default of the organization either.");
        }
    }

    /// <summary>
    /// Applies the settings of a configuration plugin.
    /// </summary>
    /// <param name="settingsLines">The Lua lines which set values in the table SETTINGS.</param>
    /// <param name="isAccepted">Whether the number of the plugin has to be accepted.</param>
    /// <returns>Whether the number is locked afterward.</returns>
    private async Task<bool> ApplyPluginAsync(string settingsLines, bool isAccepted = true)
    {
        var state = LuaState.Create();
        state.OpenBasicLibrary();

        await state.DoStringAsync($"""
                                   SETTINGS = {"{}"}
                                   {settingsLines}
                                   """);

        var processed = ManagedConfiguration.TryProcessConfiguration(x => x.Tools, x => x.MaxToolCalls, PLUGIN_ID, state.Environment["SETTINGS"].Read<LuaTable>(), false, validator: DataTools.IsValidMaxToolCalls);
        Assert.That(processed, Is.EqualTo(isAccepted));

        ManagedConfiguration.TryGet(x => x.Tools, x => x.MaxToolCalls, out var configMeta);
        return configMeta.IsLocked;
    }
}