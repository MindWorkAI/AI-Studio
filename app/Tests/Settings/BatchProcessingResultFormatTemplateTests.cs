using AIStudio.Settings;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks which template for the result files an organization can preselect for the Batch Processing
/// assistant through a configuration plugin.
/// </summary>
/// <remarks>
/// The plugin runs for real, because only PluginConfiguration resolves a path relative to the plugin
/// directory. The settings are reached through Program.SERVICE_PROVIDER, as in the app, and the managed
/// state of a setting is static, which is why this fixture does not run alongside others.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class BatchProcessingResultFormatTemplateTests
{
    private static readonly Guid PLUGIN_ID = Guid.Parse("5c1e7a93-0d4b-4f62-a8e5-3b9d2f6c1a07");

    /// <summary>
    /// The path a user chose before the plugin started.
    /// </summary>
    private const string USER_TEMPLATE = "/Users/someone/Templates/Own.dotx";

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
        File.WriteAllBytes(Path.Combine(this.testDirectory, "Outside.dotx"), [1]);

        // Only builds its HTTP clients. Nothing connects, because the plugin of this test defines no provider:
        this.rustService = new RustService("1", "unused");

        // Creating the settings data registers every managed setting:
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService);
        this.settingsManager.ConfigurationData.BatchProcessing.ResultFormatTemplatePath = USER_TEMPLATE;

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
    public async Task ATemplateThePluginShipsIsFoundByItsRelativePath()
    {
        using var plugin = await this.RunPluginAsync("templates/Report.dotx");

        Assert.That(this.ResultFormatTemplatePath, Is.EqualTo(Path.Combine(Path.GetFullPath(this.pluginDirectory), "templates", "Report.dotx")));
    }

    [TestCase("../Outside.dotx", Description = "A relative path must not leave the plugin directory, although the file exists.")]
    [TestCase("templates/Missing.dotx", Description = "A file the plugin ships has to exist.")]
    public async Task APathThePluginCannotUseLeavesTheChoiceOfTheUser(string configuredPath)
    {
        using var plugin = await this.RunPluginAsync(configuredPath);

        ManagedConfiguration.TryGet(x => x.BatchProcessing, x => x.ResultFormatTemplatePath, out var configMeta);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.ResultFormatTemplatePath, Is.EqualTo(USER_TEMPLATE));
            Assert.That(configMeta.IsLocked, Is.False, "A rejected path locks nothing.");
        }
    }

    private string ResultFormatTemplatePath => this.settingsManager.ConfigurationData.BatchProcessing.ResultFormatTemplatePath;

    /// <summary>
    /// Starts a configuration plugin from the plugin directory of the test, which preselects a template.
    /// </summary>
    /// <param name="templatePath">The path as the plugin writes it.</param>
    /// <returns>The started configuration plugin.</returns>
    private async Task<PluginConfiguration> RunPluginAsync(string templatePath)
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
            CONFIG["SETTINGS"] = {}
            CONFIG["SETTINGS"]["DataBatchProcessing.ResultFormatTemplatePath"] = "{{templatePath}}"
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