using AIStudio.Settings;
using AIStudio.Tools;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks which template for the result files an organization can preselect for the Batch Processing
/// assistant through a configuration plugin.
/// </summary>
/// <remarks>
/// The plugin runs for real, because only PluginConfiguration stores the document templates of a plugin and
/// resolves their paths relative to the plugin directory. The settings are reached through
/// Program.SERVICE_PROVIDER, as in the app, and the managed state of a setting is static, which is why this
/// fixture does not run alongside others.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class BatchProcessingResultDocumentTemplateTests
{
    private static readonly Guid PLUGIN_ID = Guid.Parse("5c1e7a93-0d4b-4f62-a8e5-3b9d2f6c1a07");

    /// <summary>
    /// The ID of the document template the plugin ships.
    /// </summary>
    private const string PLUGIN_TEMPLATE_ID = "8f3b2c1d-6e4a-4b7f-9c2d-1a0e5f7b3c9d";

    /// <summary>
    /// The ID of the template a user chose before the plugin started.
    /// </summary>
    private const string USER_TEMPLATE_ID = "2a7c9e4b-1f3d-4c6a-8b5e-0d9f7a3c1e6b";

    private string testDirectory = string.Empty;
    private string pluginDirectory = string.Empty;
    private RustService rustService = null!;
    private SettingsManager settingsManager = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;

    [SetUp]
    public void CreateSettingsAndPluginDirectory()
    {
        this.testDirectory = Path.Combine(Path.GetTempPath(), $"batch-result-template-{Guid.NewGuid():N}");
        this.pluginDirectory = Path.Combine(this.testDirectory, "plugin");
        Directory.CreateDirectory(Path.Combine(this.pluginDirectory, "templates"));
        File.WriteAllBytes(Path.Combine(this.pluginDirectory, "templates", "Report.dotx"), [1]);

        // Only builds its HTTP clients. Nothing connects, because the plugin of this test defines no provider:
        this.rustService = new RustService("1", "unused");

        // Creating the settings data registers every managed setting:
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService);
        this.settingsManager.ConfigurationData.BatchProcessing.ResultDocumentTemplate = USER_TEMPLATE_ID;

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
        Directory.Delete(this.testDirectory, true);
    }

    [Test]
    public async Task ADocumentTemplateOfThePluginIsPresetByItsId()
    {
        using var plugin = await this.RunPluginAsync(PLUGIN_TEMPLATE_ID);

        var chosenTemplate = this.settingsManager.ConfigurationData.DocumentTemplates.FindServing(FileTypes.MS_WORD_TEMPLATE, this.ResultDocumentTemplate);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.ResultDocumentTemplate, Is.EqualTo(PLUGIN_TEMPLATE_ID));
            Assert.That(chosenTemplate?.FilePath, Is.EqualTo(Path.Combine(Path.GetFullPath(this.pluginDirectory), "templates", "Report.dotx")), "The ID leads to the file the plugin ships.");
        }
    }

    /// <summary>
    /// Users choose among document templates freely, so a plugin only presets the template.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task TheTemplateIsADefaultWhateverAllowUserOverrideSays(bool allowUserOverride)
    {
        using var plugin = await this.RunPluginAsync(PLUGIN_TEMPLATE_ID, allowUserOverride);

        ManagedConfiguration.TryGet(x => x.BatchProcessing, x => x.ResultDocumentTemplate, out var configMeta);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.ResultDocumentTemplate, Is.EqualTo(PLUGIN_TEMPLATE_ID));
            Assert.That(configMeta.IsLocked, Is.False);
            Assert.That(configMeta.ManagedMode, Is.EqualTo(ManagedConfigurationMode.EDITABLE_DEFAULT));
            Assert.That(configMeta.EditableDefaultByConfigPluginId, Is.EqualTo(PLUGIN_ID));
        }
    }

    [TestCase("templates/Report.dotx", Description = "A path is no ID, even when it names the file of a document template.")]
    [TestCase("Report", Description = "Neither is the name of a document template.")]
    public async Task AValueWhichIsNoIdLeavesTheChoiceOfTheUser(string configuredValue)
    {
        using var plugin = await this.RunPluginAsync(configuredValue);

        ManagedConfiguration.TryGet(x => x.BatchProcessing, x => x.ResultDocumentTemplate, out var configMeta);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.ResultDocumentTemplate, Is.EqualTo(USER_TEMPLATE_ID));
            Assert.That(configMeta.EditableDefaultByConfigPluginId, Is.EqualTo(Guid.Empty), "A value which is no ID presets nothing.");
        }
    }

    private string ResultDocumentTemplate => this.settingsManager.ConfigurationData.BatchProcessing.ResultDocumentTemplate;

    /// <summary>
    /// Starts a configuration plugin from the plugin directory of the test, which ships a Word template and
    /// preselects a template for the result files.
    /// </summary>
    /// <param name="configuredValue">The value the plugin gives the setting.</param>
    /// <param name="allowUserOverride">What the plugin states in the companion, which has no effect on this setting.</param>
    /// <returns>The started configuration plugin.</returns>
    private async Task<PluginConfiguration> RunPluginAsync(string configuredValue, bool allowUserOverride = false)
    {
        var code = $$"""
            ID = "{{PLUGIN_ID}}"
            NAME = "Configuration for the tests"
            DESCRIPTION = "A configuration plugin which preselects a template for the result files."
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
            CONFIG["DOCUMENT_TEMPLATES"] = {}
            CONFIG["DOCUMENT_TEMPLATES"][1] = {
                ["Id"] = "{{PLUGIN_TEMPLATE_ID}}",
                ["Name"] = "Report",
                ["FilePath"] = "templates/Report.dotx",
            }
            CONFIG["SETTINGS"] = {}
            CONFIG["SETTINGS"]["DataBatchProcessing.ResultDocumentTemplate"] = "{{configuredValue}}"
            CONFIG["SETTINGS"]["DataBatchProcessing.ResultDocumentTemplate.AllowUserOverride"] = {{(allowUserOverride ? "true" : "false")}}
            """;

        var plugin = await PluginFactory.Load(this.pluginDirectory, code);
        if (plugin is not PluginConfiguration { IsValid: true } configurationPlugin)
        {
            var issues = string.Join(" ", plugin.Issues);
            plugin.Dispose();
            throw new InvalidOperationException($"The code of this test did not produce a valid configuration plugin: {issues}");
        }

        await configurationPlugin.InitializeAsync(false);
        return configurationPlugin;
    }
}