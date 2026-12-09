using AIStudio.Settings;
using AIStudio.Settings.DataModel;

using Lua;
using Lua.Standard;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks what an organization sets through a configuration plugin for confirming tool calls.
/// </summary>
/// <remarks>
/// An organization either locks both settings or presets them, so that users may still change them in the
/// tool settings. The settings are reached through Program.SERVICE_PROVIDER, as in the app, because a managed
/// setting writes its value and its lock there.
/// </remarks>
[TestFixture]
public sealed class ToolApprovalSettingsTests
{
    private static readonly Guid PLUGIN_ID = Guid.Parse("4b7e2c19-8d35-4f60-a1c2-6e9f03d5b874");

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
    public void TheDefaultsAskForToolsRequiringConfirmationAndAllowApprovingForTheWholeChat()
    {
        var settings = new DataTools();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings.ToolApprovalMode, Is.EqualTo(ToolApprovalMode.ASK_FOR_TOOLS_REQUIRING_APPROVAL));
            Assert.That(settings.AllowApprovingToolsForWholeChat, Is.True);
            Assert.That(settings.ToolApprovalByToolId, Is.Empty, "Without an organization, the defaults of the tools decide.");
            Assert.That(settings.UserToolApprovalByToolId, Is.Empty);
        }
    }

    [Test]
    public async Task APluginLocksTheModeByDefault()
    {
        var table = await CreateSettingsTableAsync("""SETTINGS["DataTools.ToolApprovalMode"] = "ASK_FOR_EVERY_TOOL" """);

        var processed = ManagedConfiguration.TryProcessConfiguration(x => x.Tools, x => x.ToolApprovalMode, PLUGIN_ID, table, false);

        ManagedConfiguration.TryGet(x => x.Tools, x => x.ToolApprovalMode, out var configMeta);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(processed, Is.True);
            Assert.That(this.settingsManager.ConfigurationData.Tools.ToolApprovalMode, Is.EqualTo(ToolApprovalMode.ASK_FOR_EVERY_TOOL));
            Assert.That(configMeta.IsLocked, Is.True, "Without AllowUserOverride, the organization locks the mode.");
        }
    }

    [Test]
    public async Task APluginMayLeaveTheModeToTheUser()
    {
        var table = await CreateSettingsTableAsync("""
                                                   SETTINGS["DataTools.ToolApprovalMode"] = "ASK_FOR_EVERY_TOOL"
                                                   SETTINGS["DataTools.ToolApprovalMode.AllowUserOverride"] = true
                                                   """);

        ManagedConfiguration.TryProcessConfiguration(x => x.Tools, x => x.ToolApprovalMode, PLUGIN_ID, table, false);

        ManagedConfiguration.TryGet(x => x.Tools, x => x.ToolApprovalMode, out var configMeta);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.settingsManager.ConfigurationData.Tools.ToolApprovalMode, Is.EqualTo(ToolApprovalMode.ASK_FOR_EVERY_TOOL));
            Assert.That(configMeta.IsLocked, Is.False, "With AllowUserOverride, the mode is a default of the organization which the user may change.");
        }
    }

    [Test]
    public async Task APluginMayLeaveApprovingForTheWholeChatToTheUser()
    {
        var table = await CreateSettingsTableAsync("""
                                                   SETTINGS["DataTools.AllowApprovingToolsForWholeChat"] = false
                                                   SETTINGS["DataTools.AllowApprovingToolsForWholeChat.AllowUserOverride"] = true
                                                   """);

        ManagedConfiguration.TryProcessConfiguration(x => x.Tools, x => x.AllowApprovingToolsForWholeChat, PLUGIN_ID, table, false);

        ManagedConfiguration.TryGet(x => x.Tools, x => x.AllowApprovingToolsForWholeChat, out var configMeta);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.settingsManager.ConfigurationData.Tools.AllowApprovingToolsForWholeChat, Is.False);
            Assert.That(configMeta.IsLocked, Is.False, "With AllowUserOverride, the value is a default of the organization which the user may change.");
        }
    }

    /// <summary>
    /// Runs the Lua lines of a plugin which fill its table of settings.
    /// </summary>
    /// <param name="settingsLines">The lines which set values in the table SETTINGS.</param>
    /// <returns>The table of settings.</returns>
    private static async Task<LuaTable> CreateSettingsTableAsync(string settingsLines)
    {
        var state = LuaState.Create();
        state.OpenBasicLibrary();

        await state.DoStringAsync($"""
                                   SETTINGS = {"{}"}
                                   {settingsLines}
                                   """);

        if (!state.Environment["SETTINGS"].TryRead<LuaTable>(out var settingsTable))
            throw new InvalidOperationException("The settings of this test are not a Lua table.");

        return settingsTable;
    }
}