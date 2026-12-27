using AIStudio.Settings;
using AIStudio.Settings.DataModel;

using Lua;
using Lua.Standard;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks who decides whether the AI searches its tools: the user, or an organization through a configuration plugin.
/// </summary>
[TestFixture]
public sealed class ToolSearchSettingTests
{
    private static readonly Guid PLUGIN_ID = Guid.Parse("9c51e0d7-2b64-4a8f-b3d9-71f0a6c2e845");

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
    public void TheSearchIsOnByDefault() => Assert.That(new DataTools().UseToolSearch, Is.True);

    [TestCase(false)]
    [TestCase(true)]
    public async Task AnOrganizationMaySwitchTheSearchOff(bool mayUserOverride)
    {
        var state = LuaState.Create();
        state.OpenBasicLibrary();
        await state.DoStringAsync($"""
                                   SETTINGS = {"{}"}
                                   SETTINGS["DataTools.UseToolSearch"] = false
                                   SETTINGS["DataTools.UseToolSearch.AllowUserOverride"] = {(mayUserOverride ? "true" : "false")}
                                   """);

        var processed = ManagedConfiguration.TryProcessConfiguration(x => x.Tools, x => x.UseToolSearch, PLUGIN_ID, state.Environment["SETTINGS"].Read<LuaTable>(), false);

        ManagedConfiguration.TryGet(x => x.Tools, x => x.UseToolSearch, out var configMeta);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(processed, Is.True);
            Assert.That(this.settingsManager.ConfigurationData.Tools.UseToolSearch, Is.False);
            Assert.That(configMeta.IsLocked, Is.EqualTo(!mayUserOverride));
        }
    }
}