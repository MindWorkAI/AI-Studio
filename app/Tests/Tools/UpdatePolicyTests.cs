using System.Linq.Expressions;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;

using Lua;
using Lua.Standard;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks which updates AI Studio searches for and which it installs by itself.
/// </summary>
/// <remarks>
/// The newest version may have a serious bug, so somebody goes back to the older one until the fix
/// arrives. These tests play that older version: it must not bring the faulty version back by itself,
/// it has to install the fix, and it has to respect what an organization decided. The settings are
/// reached through Program.SERVICE_PROVIDER, and both the managed state of a setting and the data
/// directory are static, which is why this fixture does not run alongside others.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class UpdatePolicyTests
{
    private const string OLDER_VERSION = "27.1.1";
    private const string FAULTY_VERSION = "27.2.1";
    private const string FIXED_VERSION = "27.2.2";

    private const string UPDATE_INSTALLATION = "DataApp.UpdateInstallation";
    private const string UPDATE_INTERVAL = "DataApp.UpdateInterval";

    private static readonly Guid ORGANIZATION_PLUGIN_ID = Guid.Parse("3f9a6b17-52c8-4d0e-a6f1-8b7d2e94c035");

    private SettingsManager settingsManager = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;
    private Func<Guid, bool> previousIsOrganizationPlugin = null!;
    private string? previousDataDirectory;
    private string testDirectory = string.Empty;

    private DataApp AppSettings => this.settingsManager.ConfigurationData.App;

    [SetUp]
    public void CreateSettings()
    {
        // Creating the settings data registers every managed setting:
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);

        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(this.settingsManager).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;

        this.previousIsOrganizationPlugin = ManagedConfiguration.IsOrganizationPlugin;
        ManagedConfiguration.IsOrganizationPlugin = pluginId => pluginId == ORGANIZATION_PLUGIN_ID;

        this.previousDataDirectory = SettingsManager.DataDirectory;
        this.testDirectory = Path.Combine(Path.GetTempPath(), $"ai-studio-update-policy-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.testDirectory);
        SettingsManager.DataDirectory = this.testDirectory;
    }

    [TearDown]
    public void RestoreApplicationState()
    {
        // The managed state of a setting outlives this fixture, so we release what the plugin took over:
        RemoveThePluginOfTheOrganization();
        ManagedConfiguration.IsOrganizationPlugin = this.previousIsOrganizationPlugin;

        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        this.serviceProvider.Dispose();

        SettingsManager.DataDirectory = this.previousDataDirectory;
        Directory.Delete(this.testDirectory, true);
    }

    [Test]
    public async Task ManualInstallationsHoldNothingBack()
    {
        await GoBackToTheOlderVersion();
        this.AppSettings.UpdateInstallation = UpdateInstallation.MANUAL;

        Assert.That(await this.HoldsBack(FAULTY_VERSION), Is.False, "AI Studio offers every update anyway, so there is no reason to explain.");
    }

    [Test]
    public async Task TheFaultyVersionDoesNotComeBackByItself()
    {
        await GoBackToTheOlderVersion();
        this.AppSettings.UpdateInstallation = UpdateInstallation.AUTOMATIC;

        Assert.That(await this.HoldsBack(FAULTY_VERSION), Is.True);
    }

    [Test]
    public async Task TheVersionWithTheFixInstallsByItself()
    {
        await GoBackToTheOlderVersion();
        this.AppSettings.UpdateInstallation = UpdateInstallation.AUTOMATIC;

        Assert.That(await this.HoldsBack(FIXED_VERSION), Is.False);
    }

    [Test]
    public async Task WithoutAnythingKnownEveryUpdateInstallsByItself()
    {
        this.AppSettings.UpdateInstallation = UpdateInstallation.AUTOMATIC;

        Assert.That(await this.HoldsBack(FAULTY_VERSION), Is.False);
    }

    [Test]
    public async Task ALockedAutomaticInstallationOfTheOrganizationAppliesToEveryVersion()
    {
        await GoBackToTheOlderVersion();
        await ConfigureInstallationAsync("AUTOMATIC", allowUserOverride: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.HoldsBack(FAULTY_VERSION), Is.False, "The organization decided, and its IT takes care of a faulty version.");
            Assert.That(await this.HoldsBack(FIXED_VERSION), Is.False);
        }
    }

    [Test]
    public async Task ALockedManualInstallationOfTheOrganizationHoldsNothingBack()
    {
        await GoBackToTheOlderVersion();
        this.AppSettings.UpdateInstallation = UpdateInstallation.AUTOMATIC;
        await ConfigureInstallationAsync("MANUAL", allowUserOverride: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.AppSettings.UpdateInstallation, Is.EqualTo(UpdateInstallation.MANUAL));
            Assert.That(await this.HoldsBack(FAULTY_VERSION), Is.False);
        }
    }

    [Test]
    public async Task AnEditableDefaultOfTheOrganizationCountsLikeAChoiceOfTheUser()
    {
        await GoBackToTheOlderVersion();
        await ConfigureInstallationAsync("AUTOMATIC", allowUserOverride: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.AppSettings.UpdateInstallation, Is.EqualTo(UpdateInstallation.AUTOMATIC), "The default of the organization applies as long as the user chose nothing else.");
            Assert.That(await this.HoldsBack(FAULTY_VERSION), Is.True);
            Assert.That(await this.HoldsBack(FIXED_VERSION), Is.False);
        }
    }

    [Test]
    public async Task ALockFromTheStoredSettingsCountsLikeOneOfARunningPlugin()
    {
        //
        // The settings of a newer version are locked for the older one, which then starts from its own copy.
        // That copy holds the lock, but no plugin applied it yet:
        //
        await GoBackToTheOlderVersion();
        this.AppSettings.UpdateInstallation = UpdateInstallation.AUTOMATIC;
        this.settingsManager.ConfigurationData.ManagedLockedConfigurations[UPDATE_INSTALLATION] = ORGANIZATION_PLUGIN_ID;

        Assert.That(await this.HoldsBack(FAULTY_VERSION), Is.False);
    }

    [Test]
    public async Task ALockEndsWithItsPlugin()
    {
        await GoBackToTheOlderVersion();
        this.AppSettings.UpdateInstallation = UpdateInstallation.AUTOMATIC;
        await ConfigureInstallationAsync("AUTOMATIC", allowUserOverride: false);
        var isHeldBackWithPlugin = await this.HoldsBack(FAULTY_VERSION);

        RemoveThePluginOfTheOrganization();
        this.AppSettings.UpdateInstallation = UpdateInstallation.AUTOMATIC;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isHeldBackWithPlugin, Is.False);
            Assert.That(await this.HoldsBack(FAULTY_VERSION), Is.True, "Nobody manages the setting anymore, so it is the choice of the user again.");
        }
    }

    [Test]
    public async Task AfterGoingBackOnlyTheVersionWithTheFixInstallsByItself()
    {
        this.AppSettings.UpdateInstallation = UpdateInstallation.AUTOMATIC;

        // The older version finds the faulty one and installs it:
        await StartVersion(OLDER_VERSION);
        var isHeldBackAtFirst = await this.HoldsBack(FAULTY_VERSION);
        await CreateNewestInstalledVersion().RememberInstallationAsync(FAULTY_VERSION);

        // The faulty version never manages to start, so the user installs the older one again:
        await StartVersion(OLDER_VERSION);
        var isHeldBackAfterGoingBack = await this.HoldsBack(FAULTY_VERSION);

        // Then the fix arrives:
        var isFixHeldBack = await this.HoldsBack(FIXED_VERSION);
        await CreateNewestInstalledVersion().RememberInstallationAsync(FIXED_VERSION);
        await StartVersion(FIXED_VERSION);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isHeldBackAtFirst, Is.False, "Nobody knows yet that the version is faulty.");
            Assert.That(isHeldBackAfterGoingBack, Is.True);
            Assert.That(isFixHeldBack, Is.False);
        }
    }

    [Test]
    public async Task AnUpdateWhoseDownloadFailedInstallsByItselfNextTime()
    {
        this.AppSettings.UpdateInstallation = UpdateInstallation.AUTOMATIC;
        await StartVersion(OLDER_VERSION);
        var newestInstalledVersion = CreateNewestInstalledVersion();
        await newestInstalledVersion.RememberInstallationAsync(FAULTY_VERSION);
        await newestInstalledVersion.ForgetInstallationAsync();

        Assert.That(await this.HoldsBack(FAULTY_VERSION), Is.False);
    }

    [TestCase("HOURLY", true, true)]
    [TestCase("NO_CHECK", false, true)]
    [TestCase("DISABLE_UPDATES", false, false)]
    public async Task TheOrganizationDecidesHowAIStudioSearches(string interval, bool allowsAutomaticChecks, bool allowsManualChecks)
    {
        await ConfigureAsync(UPDATE_INTERVAL, x => x.UpdateInterval, interval, allowUserOverride: false);
        var updatePolicy = this.CreatePolicy(InstallationKind.USER);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(updatePolicy.AllowsAutomaticChecks, Is.EqualTo(allowsAutomaticChecks));
            Assert.That(updatePolicy.AllowsManualChecks, Is.EqualTo(allowsManualChecks));
            Assert.That(updatePolicy.AllowsInstallations, Is.EqualTo(allowsManualChecks), "Whatever AI Studio may find, it may also install.");
        }
    }

    [TestCase(InstallationKind.MANAGED, LinuxPackageType.NOT_APPLICABLE)]
    [TestCase(InstallationKind.UNSUPPORTED_LOCATION, LinuxPackageType.NOT_APPLICABLE)]
    [TestCase(InstallationKind.DEVELOPMENT, LinuxPackageType.NOT_APPLICABLE)]
    [TestCase(InstallationKind.USER, LinuxPackageType.FLATPAK)]
    public void WhatSomebodyElseUpdatesNeverUpdatesItself(InstallationKind installationKind, LinuxPackageType packageType)
    {
        this.AppSettings.UpdateInstallation = UpdateInstallation.AUTOMATIC;
        var updatePolicy = this.CreatePolicy(installationKind, packageType);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(updatePolicy.AllowsAutomaticChecks, Is.False);
            Assert.That(updatePolicy.AllowsManualChecks, Is.False);
            Assert.That(updatePolicy.AllowsInstallations, Is.False);
        }
    }

    /// <summary>
    /// Plays a computer on which the faulty version ran before somebody installed the older one again.
    /// </summary>
    private static async Task GoBackToTheOlderVersion()
    {
        await StartVersion(FAULTY_VERSION);
        await StartVersion(OLDER_VERSION);
    }

    /// <summary>
    /// Plays the start of an installed version, which is a process of its own.
    /// </summary>
    private static Task StartVersion(string version) => CreateNewestInstalledVersion().RememberStartAsync(version);

    private static NewestInstalledVersion CreateNewestInstalledVersion() => new(CreateRuntimeInfo(InstallationKind.USER, LinuxPackageType.NOT_APPLICABLE), NullLogger<NewestInstalledVersion>.Instance);

    private static RuntimeInfoResponse CreateRuntimeInfo(InstallationKind installationKind, LinuxPackageType packageType) => new(string.Empty, string.Empty, packageType, installationKind, null);

    private UpdatePolicy CreatePolicy(InstallationKind installationKind, LinuxPackageType packageType = LinuxPackageType.NOT_APPLICABLE) =>
        new(this.settingsManager, CreateRuntimeInfo(installationKind, packageType), CreateNewestInstalledVersion());

    private Task<bool> HoldsBack(string offeredVersion) => this.CreatePolicy(InstallationKind.USER).HoldsBackAutomaticInstallationAsync(offeredVersion);

    private static void RemoveThePluginOfTheOrganization() => ManagedConfiguration.CleanupLeftOverManagedConfigurations([], new HashSet<Guid>());

    private static Task ConfigureInstallationAsync(string value, bool allowUserOverride) => ConfigureAsync(UPDATE_INSTALLATION, x => x.UpdateInstallation, value, allowUserOverride);

    /// <summary>
    /// Lets the configuration plugin of the organization set an app setting.
    /// </summary>
    /// <param name="settingName">The name of the setting.</param>
    /// <param name="property">The property which holds the setting.</param>
    /// <param name="value">The value, as the plugin names it.</param>
    /// <param name="allowUserOverride">True when the plugin offers the value as an editable default instead of locking it.</param>
    private static async Task ConfigureAsync<TValue>(string settingName, Expression<Func<DataApp, TValue>> property, string value, bool allowUserOverride)
        where TValue : struct, Enum
    {
        var state = LuaState.Create();
        state.OpenBasicLibrary();
        state.OpenTableLibrary();

        await state.DoStringAsync($$"""
                                    SETTINGS = {}
                                    SETTINGS["{{settingName}}"] = "{{value}}"
                                    SETTINGS["{{settingName}}.AllowUserOverride"] = {{(allowUserOverride ? "true" : "false")}}
                                    """);

        if (!state.Environment["SETTINGS"].TryRead<LuaTable>(out var settings))
            throw new InvalidOperationException("The settings of this test are not a Lua table.");

        Assert.That(ManagedConfiguration.TryProcessConfiguration(x => x.App, property, ORGANIZATION_PLUGIN_ID, settings, false), Is.True, "The plugin of the organization has to reach the setting.");
    }
}