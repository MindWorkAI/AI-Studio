using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;

using Lua;
using Lua.Standard;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolPlugins;

/// <summary>
/// Checks whose configuration plugins may approve tool plugins, and what is left once one of them is gone.
/// </summary>
/// <remarks>
/// How an approval is read and combined is checked in PluginApprovalsTests. The managed state of a
/// setting is static, which is why this fixture does not run alongside others.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ToolPluginApprovalsTests
{
    private const string TOOL_PLUGIN_KIND = "tool plugin";

    private static readonly Guid COMPANY_PLUGIN_ID = Guid.Parse("b1d97c35-08fa-4e6b-93c2-5a7e4f1d0862");
    private static readonly Guid DEPARTMENT_PLUGIN_ID = Guid.Parse("47a0f2e8-6c1d-4b95-8e73-c9d5a2b10f64");

    private SettingsManager settingsManager = null!;
    private ConfigMeta<DataToolPlugins, IList<DataToolPluginApproval>> approvals = null!;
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

        Assert.That(ManagedConfiguration.TryGet(x => x.ToolPlugins, x => x.ApprovedToolPlugins, out this.approvals), Is.True, "The approvals are a managed setting.");
    }

    [TearDown]
    public void RestoreApplicationState()
    {
        // The managed state of a setting outlives this fixture, so we release what the plugins took over:
        this.approvals.RemovePluginContribution(COMPANY_PLUGIN_ID);
        this.approvals.RemovePluginContribution(DEPARTMENT_PLUGIN_ID);
        ManagedConfiguration.CleanupLeftOverManagedConfigurations([], new HashSet<Guid>());

        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        this.serviceProvider.Dispose();
    }

    [Test]
    public async Task ALocalConfigurationPluginApprovesNothing()
    {
        var state = LuaState.Create();
        state.OpenBasicLibrary();
        await state.DoStringAsync($$"""SETTINGS = { ["{{this.approvals.SettingName}}"] = { "ABC1" } }""");
        var localPluginPath = Path.Combine(Path.GetTempPath(), "ai-studio-local-configuration-plugin");

        PluginApprovals.Process(this.approvals, state.Environment["SETTINGS"].Read<LuaTable>(), DEPARTMENT_PLUGIN_ID, localPluginPath, TOOL_PLUGIN_KIND, dryRun: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.settingsManager.ConfigurationData.ToolPlugins.ApprovedToolPlugins, Is.Empty);
            Assert.That(this.approvals.PluginContributions, Is.Empty);
            Assert.That(this.approvals.IsLocked, Is.False);
        }
    }

    [Test]
    public void TheApprovalsOfSeveralConfigurationPluginsAddUp()
    {
        this.approvals.SetPluginContribution([new() { PluginHash = "ABC1" }], COMPANY_PLUGIN_ID);
        this.approvals.SetPluginContribution([new() { PluginHash = "ABC1", Activate = true }, new() { PluginHash = "ABC2" }], DEPARTMENT_PLUGIN_ID);

        var hasChanged = PluginConfiguration.RefreshApprovedToolPlugins();
        var hasChangedAgain = PluginConfiguration.RefreshApprovedToolPlugins();

        var approvedPlugins = this.settingsManager.ConfigurationData.ToolPlugins.ApprovedToolPlugins;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(hasChanged, Is.True);
            Assert.That(hasChangedAgain, Is.False, "Without a change, the settings must not be stored on every start.");
            Assert.That(approvedPlugins.Select(approval => approval.PluginHash), Is.EquivalentTo(new[] { "ABC1", "ABC2" }));
            Assert.That(approvedPlugins.Single(approval => approval.PluginHash is "ABC1").Activate, Is.True);
        }
    }

    [Test]
    public void ARemovedConfigurationPluginTakesItsApprovalsAlong()
    {
        this.approvals.SetPluginContribution([new() { PluginHash = "ABC1" }], COMPANY_PLUGIN_ID);
        this.approvals.SetPluginContribution([new() { PluginHash = "ABC2" }], DEPARTMENT_PLUGIN_ID);
        PluginConfiguration.RefreshApprovedToolPlugins();

        this.approvals.RemovePluginContribution(DEPARTMENT_PLUGIN_ID);
        var hasChanged = PluginConfiguration.RefreshApprovedToolPlugins();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(hasChanged, Is.True);
            Assert.That(this.settingsManager.ConfigurationData.ToolPlugins.ApprovedToolPlugins.Select(approval => approval.PluginHash), Is.EqualTo(new[] { "ABC1" }));
        }
    }

    [Test]
    public void WithoutAnOrganizationUsersMayInstallToolPlugins()
    {
        var rules = new SettingsManager(NullLogger<SettingsManager>.Instance, null!).ConfigurationData.ToolPlugins;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rules.AllowUserInstalledToolPlugins, Is.True);
            Assert.That(rules.AllowedPermissionKindsForUserInstalled, Is.Empty);
            Assert.That(rules.ApprovedToolPlugins, Is.Empty);
        }
    }
}