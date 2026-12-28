using AIStudio.AIOperations.PluginAudit;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;

using Lua;
using Lua.Standard;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks what a value of a configuration plugin does which AI Studio does not know.
/// </summary>
/// <remarks>
/// Somebody mistyped it, or wrote it for a newer version. Where the setting protects data, leaving it to the user
/// would be looser than anything the organization can have meant, and nobody would notice. The settings are reached
/// through Program.SERVICE_PROVIDER, the log through Program.LOGGER_FACTORY, and the managed state of each setting is
/// static, which is why this fixture does not run alongside others.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class UnknownPluginValuesTests
{
    private static readonly Guid PLUGIN_ID = Guid.Parse("c4a81d67-5e92-4b3f-8d70-19f6e2b7a358");

    private SettingsManager settingsManager = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;
    private ILoggerFactory previousLoggerFactory = null!;
    private ManagedConfigurationWarnings log = null!;

    [SetUp]
    public void CreateSettings()
    {
        // Creating the settings data registers every managed setting:
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);

        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(this.settingsManager).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;

        this.previousLoggerFactory = Program.LOGGER_FACTORY;
        this.log = new ManagedConfigurationWarnings();
        Program.LOGGER_FACTORY = this.log;
    }

    [TearDown]
    public void RestoreApplicationState()
    {
        // The managed state of a setting outlives this fixture, so we release what the plugin took over:
        ManagedConfiguration.CleanupLeftOverManagedConfigurations([], new HashSet<Guid>());

        Program.LOGGER_FACTORY = this.previousLoggerFactory;
        this.log.Dispose();

        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        this.serviceProvider.Dispose();
    }

    [TestCase("\"HIHG\"", "HIHG")]
    [TestCase("\"FROM_A_NEWER_VERSION\"", "FROM_A_NEWER_VERSION")]
    [TestCase("\"4711\"", "4711")]
    [TestCase("\"LOW, MEDIUM\"", "LOW, MEDIUM")]
    [TestCase("100", "100")]
    [TestCase("true", "true")]
    public async Task AnUnknownValueLocksTheStrictestLevel(string luaValue, string loggedValue)
    {
        var table = await CreateTableAsync($"""TABLE["DataConfidence.GlobalMinimumConfidence"] = {luaValue}""");

        var processed = ManagedConfiguration.TryProcessConfiguration(x => x.Confidence, x => x.GlobalMinimumConfidence, PLUGIN_ID, table, false);

        ManagedConfiguration.TryGet(x => x.Confidence, x => x.GlobalMinimumConfidence, out var configMeta);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(processed, Is.True);
            Assert.That(this.settingsManager.ConfigurationData.Confidence.GlobalMinimumConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(configMeta.IsLocked, Is.True, "The organization locked the setting, so the user must not change it, whatever the organization mistyped.");
            Assert.That(this.log.Warnings, Has.Count.EqualTo(1));
            Assert.That(this.log.Warnings.Single(), Does.Contain(PLUGIN_ID.ToString()).And.Contain("DataConfidence.GlobalMinimumConfidence").And.Contain($"'{loggedValue}'").And.Contain("'HIGH'"), "The IT department has to find the plugin, the setting, and the value.");
        }
    }

    [Test]
    public async Task AnUnknownPresetPresetsTheStrictestValue()
    {
        var table = await CreateTableAsync("""
                                           TABLE["DataConfidence.ConfidenceScheme"] = "TRUST_EUROPA"
                                           TABLE["DataConfidence.ConfidenceScheme.AllowUserOverride"] = true
                                           """);

        ManagedConfiguration.TryProcessConfiguration(x => x.Confidence, x => x.ConfidenceScheme, PLUGIN_ID, table, false);

        ManagedConfiguration.TryGet(x => x.Confidence, x => x.ConfidenceScheme, out var configMeta);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.settingsManager.ConfigurationData.Confidence.ConfidenceScheme, Is.EqualTo(ConfidenceSchemes.LOCAL_TRUST_ONLY));
            Assert.That(configMeta.IsLocked, Is.False, "The organization left the choice to the user.");
        }
    }

    [Test]
    public async Task EveryKindOfProtectionGetsItsStrictestValue()
    {
        var table = await CreateTableAsync("""
                                           TABLE["DataTools.ToolApprovalMode"] = "ASK_ALWAYS"
                                           TABLE["DataApp.ImageInputMode"] = "OFF"
                                           TABLE["DataApp.EnterpriseEncryptionExportFormat"] = "V3"
                                           TABLE["DataAssistantPluginAudit.MinimumLevel"] = "VERY_SAFE"
                                           TABLE["DataMailboxes.MinimumOutboundDataRestriction"] = "NOTHING"
                                           TABLE["DataSourceSecuritySettings.MinimumOutboundDataRestriction"] = "NOTHING"
                                           TABLE["DataApp.UpdateInterval"] = "MONTHLY"
                                           """);

        ManagedConfiguration.TryProcessConfiguration(x => x.Tools, x => x.ToolApprovalMode, PLUGIN_ID, table, false);
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.ImageInputMode, PLUGIN_ID, table, false);
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.EnterpriseEncryptionExportFormat, PLUGIN_ID, table, false);
        ManagedConfiguration.TryProcessConfiguration(x => x.AssistantPluginAudit, x => x.MinimumLevel, PLUGIN_ID, table, false);
        ManagedConfiguration.TryProcessConfiguration(x => x.MailboxSettings, x => x.MinimumOutboundDataRestriction, PLUGIN_ID, table, false);
        ManagedConfiguration.TryProcessConfiguration(x => x.DataSourceSecurity, x => x.MinimumOutboundDataRestriction, PLUGIN_ID, table, false);
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.UpdateInterval, PLUGIN_ID, table, false);

        var data = this.settingsManager.ConfigurationData;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(data.Tools.ToolApprovalMode, Is.EqualTo(ToolApprovalMode.ASK_FOR_EVERY_TOOL));
            Assert.That(data.App.ImageInputMode, Is.EqualTo(ImageInputMode.DISABLED));
            Assert.That(data.App.EnterpriseEncryptionExportFormat, Is.EqualTo(EnterpriseEncryptionFormat.V2));
            Assert.That(data.AssistantPluginAudit.MinimumLevel, Is.EqualTo(PluginAuditLevel.SAFE));
            Assert.That(data.MailboxSettings.MinimumOutboundDataRestriction, Is.EqualTo(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES));
            Assert.That(data.DataSourceSecurity.MinimumOutboundDataRestriction, Is.EqualTo(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES));
            Assert.That(data.App.UpdateInterval, Is.EqualTo(UpdateInterval.ONCE_STARTUP), "Protects no data, but AI Studio has to keep looking for the version which fixes a bug.");
            Assert.That(this.log.Warnings, Has.Count.EqualTo(7), "Each value is reported.");
        }
    }

    [Test]
    public async Task AnUnknownValueOfASettingWhichProtectsNothingIsIgnored()
    {
        this.settingsManager.ConfigurationData.App.StartPage = StartPage.CHAT;
        var table = await CreateTableAsync("""TABLE["DataApp.StartPage"] = "CHATS" """);

        var processed = ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.StartPage, PLUGIN_ID, table, false);

        ManagedConfiguration.TryGet(x => x.App, x => x.StartPage, out var configMeta);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(processed, Is.False);
            Assert.That(this.settingsManager.ConfigurationData.App.StartPage, Is.EqualTo(StartPage.CHAT), "The choice of the user stays.");
            Assert.That(configMeta.IsLocked, Is.False);
            Assert.That(this.log.Warnings, Has.Count.EqualTo(1));
            Assert.That(this.log.Warnings.Single(), Does.Contain(PLUGIN_ID.ToString()).And.Contain("DataApp.StartPage").And.Contain("'CHATS'"));
        }
    }

    [Test]
    public async Task ADryRunNeitherAppliesNorReportsAnything()
    {
        var table = await CreateTableAsync("""
                                           TABLE["DataConfidence.GlobalMinimumConfidence"] = "HIHG"
                                           TABLE["DataApp.StartPage"] = "CHATS"
                                           TABLE["DataConfidence.CustomConfidenceScheme"] = { ["OPEN_AI"] = "HIHG" }
                                           """);

        var levelIsReadable = ManagedConfiguration.TryProcessConfiguration(x => x.Confidence, x => x.GlobalMinimumConfidence, PLUGIN_ID, table, true);
        var startPageIsReadable = ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.StartPage, PLUGIN_ID, table, true);
        ManagedConfiguration.TryProcessConfiguration(x => x.Confidence, x => x.CustomConfidenceScheme, PLUGIN_ID, table, true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(levelIsReadable, Is.True);
            Assert.That(startPageIsReadable, Is.False);
            Assert.That(this.settingsManager.ConfigurationData.Confidence.GlobalMinimumConfidence, Is.EqualTo(ConfidenceLevel.NONE));
            Assert.That(this.log.Warnings, Is.Empty, "The actual run follows and reports the values.");
        }
    }

    [Test]
    public async Task ASettingThePluginDoesNotMentionStaysAsItIs()
    {
        var table = await CreateTableAsync(string.Empty);

        var processed = ManagedConfiguration.TryProcessConfiguration(x => x.Confidence, x => x.GlobalMinimumConfidence, PLUGIN_ID, table, false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(processed, Is.False);
            Assert.That(this.settingsManager.ConfigurationData.Confidence.GlobalMinimumConfidence, Is.EqualTo(ConfidenceLevel.NONE));
            Assert.That(this.log.Warnings, Is.Empty);
        }
    }

    [Test]
    public async Task AnUnknownEntryOfTheConfidenceSchemeIsReported()
    {
        var table = await CreateTableAsync("""TABLE["DataConfidence.CustomConfidenceScheme"] = { ["OPEN_AI"] = "HIHG", ["MISTRAL"] = "MEDIUM" }""");

        ManagedConfiguration.TryProcessConfiguration(x => x.Confidence, x => x.CustomConfidenceScheme, PLUGIN_ID, table, false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.settingsManager.ConfigurationData.Confidence.CustomConfidenceScheme, Is.EqualTo(new Dictionary<LLMProviders, ConfidenceLevel> { [LLMProviders.MISTRAL] = ConfidenceLevel.MEDIUM }), "A provider without a level counts as UNKNOWN, which meets no minimum.");
            Assert.That(this.log.Warnings, Has.Count.EqualTo(1));
            Assert.That(this.log.Warnings.Single(), Does.Contain(PLUGIN_ID.ToString()).And.Contain("DataConfidence.CustomConfidenceScheme").And.Contain("'OPEN_AI' = 'HIHG'"));
        }
    }

    [TestCase("\"HIHG\"", ExpectedResult = ConfidenceLevel.HIGH)]
    [TestCase("\"4711\"", ExpectedResult = ConfidenceLevel.HIGH)]
    [TestCase("\"LOW, MEDIUM\"", ExpectedResult = ConfidenceLevel.HIGH)]
    [TestCase("100", ExpectedResult = ConfidenceLevel.HIGH)]
    [TestCase("\"low\"", ExpectedResult = ConfidenceLevel.LOW)]
    [TestCase("nil", ExpectedResult = ConfidenceLevel.NONE)]
    public async Task<ConfidenceLevel> AnUnknownLevelOfAPolicyAsksForTheHighestOne(string luaValue)
    {
        var table = await CreateTableAsync($"""
                                            TABLE["Id"] = "7d3b0c52-94ae-4e1d-a6f8-2b5c8e07d419"
                                            TABLE["PolicyName"] = "Name"
                                            TABLE["PolicyDescription"] = "Description"
                                            TABLE["AnalysisRules"] = "Analysis"
                                            TABLE["OutputRules"] = "Output"
                                            TABLE["MinimumProviderConfidence"] = {luaValue}
                                            """);

        Assert.That(DataDocumentAnalysisPolicy.TryProcessConfiguration(1, table, PLUGIN_ID, out var policy), Is.True);
        return ((DataDocumentAnalysisPolicy)policy).MinimumProviderConfidence;
    }

    /// <summary>
    /// Runs the Lua lines of a plugin which fill one of its tables.
    /// </summary>
    /// <param name="lines">The lines which set values in the table TABLE.</param>
    /// <returns>The table.</returns>
    private static async Task<LuaTable> CreateTableAsync(string lines)
    {
        var state = LuaState.Create();
        state.OpenBasicLibrary();

        await state.DoStringAsync($"""
                                   TABLE = {"{}"}
                                   {lines}
                                   """);

        return state.Environment["TABLE"].Read<LuaTable>();
    }
}