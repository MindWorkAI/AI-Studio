using System.Text;

using AIStudio.Settings;
using AIStudio.Tools;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;

using Lua;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using SharedTools.Text;

namespace AIStudio.Tests.Tools.PluginSystem;

/// <summary>
/// Checks that configuration plugins written for AI Studio v26.11.1 keep the PowerPoint template they give the
/// Slide Assistant by its path.
/// </summary>
/// <remarks>
/// Compatibility shim, remove after 2027-05-31, see documentation/compatibility-shims/2026-11-slide-template-path.md.
/// The plugins run for real from a plugin directory of their own, because only PluginConfiguration stores the document
/// templates of a plugin and resolves their paths relative to that directory. The settings are reached through
/// Program.SERVICE_PROVIDER, and the managed state of each setting is static, which is why this fixture does not run
/// alongside others.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class FormerSlideTemplatePathTests
{
    private const string FORMER_NAME = "DataSlideBuilder.TemplatePath";
    private const string CURRENT_NAME = "DataSlideBuilder.PreselectedDocumentTemplate";
    private const string TEMPLATE_PATH = "templates/Corporate.potx";

    /// <summary>
    /// The ID of a document template the plugin ships.
    /// </summary>
    private const string PLUGIN_TEMPLATE_ID = "4e7a2c9d-1b3f-4d6e-8a5c-0f9b7d3e1a2c";

    /// <summary>
    /// The ID of the template a user chose before the plugin started.
    /// </summary>
    private const string USER_TEMPLATE_ID = "9c1e5a7b-3d2f-4b8a-a6e4-7f0d2c9b5e31";

    private static readonly Guid PLUGIN_ID = Guid.Parse("7d4b1e8a-2c6f-4a93-b5e0-9f3c7a1d6b42");

    private static readonly string IMPLICIT_TEMPLATE_ID = DocumentTemplateIds.OfFormerSlideTemplateOfPlugin(PLUGIN_ID, TEMPLATE_PATH);

    private string testDirectory = string.Empty;
    private string pluginDirectory = string.Empty;
    private RustService rustService = null!;
    private SettingsManager settingsManager = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;

    [SetUp]
    public void CreateSettingsAndPluginDirectory()
    {
        this.testDirectory = Path.Combine(Path.GetTempPath(), $"former-slide-template-path-{Guid.NewGuid():N}");
        this.pluginDirectory = Path.Combine(this.testDirectory, "plugin");
        Directory.CreateDirectory(Path.Combine(this.pluginDirectory, "templates"));
        File.WriteAllBytes(Path.Combine(this.pluginDirectory, "templates", "Corporate.potx"), [1]);
        File.WriteAllBytes(Path.Combine(this.pluginDirectory, "templates", "Second.potx"), [1]);
        File.WriteAllBytes(Path.Combine(this.pluginDirectory, "templates", "Report.dotx"), [1]);
        File.WriteAllBytes(Path.Combine(this.testDirectory, "Outside.potx"), [1]);

        // Only builds its HTTP clients. Nothing connects, because the plugins of these tests define no provider:
        this.rustService = new RustService("1", "unused");

        // Creating the settings data registers every managed setting:
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService);
        this.settingsManager.ConfigurationData.SlideBuilder.PreselectedDocumentTemplate = USER_TEMPLATE_ID;

        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(this.settingsManager).AddSingleton(this.rustService).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;
    }

    [TearDown]
    public void RestoreApplicationState()
    {
        // The managed state of a setting outlives this fixture, so we release everything the plugins took over:
        ManagedConfiguration.CleanupLeftOverManagedConfigurations([], new HashSet<Guid>());

        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        this.serviceProvider.Dispose();
        this.rustService.Dispose();
        Directory.Delete(this.testDirectory, true);
    }

    [Test]
    public async Task APathPresetsADocumentTemplateWhichThePluginGetsForIt()
    {
        using var plugin = await this.RunPluginAsync($"""CONFIG["SETTINGS"]["{FORMER_NAME}"] = "{TEMPLATE_PATH}" """);

        ManagedConfiguration.TryGet(x => x.SlideBuilder, x => x.PreselectedDocumentTemplate, out var configMeta);
        var documentTemplate = this.DocumentTemplates.SingleOrDefault();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.PreselectedDocumentTemplate, Is.EqualTo(IMPLICIT_TEMPLATE_ID));
            Assert.That(configMeta.IsLocked, Is.False, "A plugin only presets the template.");
            Assert.That(configMeta.ManagedMode, Is.EqualTo(ManagedConfigurationMode.EDITABLE_DEFAULT));
            Assert.That(configMeta.EditableDefaultByConfigPluginId, Is.EqualTo(PLUGIN_ID));
            Assert.That(documentTemplate?.Id, Is.EqualTo(IMPLICIT_TEMPLATE_ID));
            Assert.That(documentTemplate?.Name, Is.EqualTo("Corporate"), "The document template is named after its file.");
            Assert.That(documentTemplate?.FilePath, Is.EqualTo(Path.Combine(Path.GetFullPath(this.pluginDirectory), "templates", "Corporate.potx")));
            Assert.That(documentTemplate?.IsEnterpriseConfiguration, Is.True);
            Assert.That(documentTemplate?.EnterpriseConfigurationPluginId, Is.EqualTo(PLUGIN_ID));
            Assert.That(this.DocumentTemplates.FindServing(FileTypes.POWER_POINT_TEMPLATE, this.PreselectedDocumentTemplate), Is.SameAs(documentTemplate), "The Slide Assistant finds the template by the ID.");
            Assert.That(plugin.DeclaredSettingsCount, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task APathWhoseCompanionForbidsOverridesStillSetsAnOrganizationDefault()
    {
        using var plugin = await this.RunPluginAsync(
            $"""CONFIG["SETTINGS"]["{FORMER_NAME}"] = "{TEMPLATE_PATH}" """,
            $"""CONFIG["SETTINGS"]["{FORMER_NAME}.AllowUserOverride"] = false""");

        ManagedConfiguration.TryGet(x => x.SlideBuilder, x => x.PreselectedDocumentTemplate, out var configMeta);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.PreselectedDocumentTemplate, Is.EqualTo(IMPLICIT_TEMPLATE_ID));
            Assert.That(configMeta.IsLocked, Is.False);
            Assert.That(configMeta.ManagedMode, Is.EqualTo(ManagedConfigurationMode.EDITABLE_DEFAULT));
            Assert.That(configMeta.EditableDefaultByConfigPluginId, Is.EqualTo(PLUGIN_ID));
            Assert.That(plugin.DeclaredSettingsCount, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task ADocumentTemplateOfThePluginWithTheSameFileLendsItsId()
    {
        using var plugin = await this.RunPluginAsync(
            DocumentTemplateLine(PLUGIN_TEMPLATE_ID, "Corporate design", @"templates\\Corporate.potx"),
            $"""CONFIG["SETTINGS"]["{FORMER_NAME}"] = "{TEMPLATE_PATH}" """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.PreselectedDocumentTemplate, Is.EqualTo(PLUGIN_TEMPLATE_ID));
            Assert.That(this.DocumentTemplates.Select(documentTemplate => documentTemplate.Id), Is.EquivalentTo(new[] { PLUGIN_TEMPLATE_ID }), "The plugin gets no second document template for the same file.");
        }
    }

    /// <summary>
    /// An organization sets both settings while its devices run v26.11.1 and v26.11.2 alike.
    /// </summary>
    [Test]
    public async Task TheCurrentSettingWinsOverTheFormerOne()
    {
        using var plugin = await this.RunPluginAsync(
            DocumentTemplateLine(PLUGIN_TEMPLATE_ID, "Corporate design", TEMPLATE_PATH),
            $"""CONFIG["SETTINGS"]["{FORMER_NAME}"] = "templates/Second.potx" """,
            $"""CONFIG["SETTINGS"]["{FORMER_NAME}.AllowUserOverride"] = true""",
            $"""CONFIG["SETTINGS"]["{CURRENT_NAME}"] = "{PLUGIN_TEMPLATE_ID}" """);

        ManagedConfiguration.TryGet(x => x.SlideBuilder, x => x.PreselectedDocumentTemplate, out var configMeta);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.PreselectedDocumentTemplate, Is.EqualTo(PLUGIN_TEMPLATE_ID));
            Assert.That(configMeta.ManagedMode, Is.EqualTo(ManagedConfigurationMode.EDITABLE_DEFAULT), "The current setting is always a default.");
            Assert.That(this.DocumentTemplates.Select(documentTemplate => documentTemplate.Id), Is.EquivalentTo(new[] { PLUGIN_TEMPLATE_ID }), "The former path adds no document template.");
            Assert.That(plugin.DeclaredSettingsCount, Is.EqualTo(1));
        }
    }

    [TestCase("templates/Missing.potx", Description = "The file does not exist.")]
    [TestCase("../Outside.potx", Description = "The file lies outside of the plugin.")]
    [TestCase("templates/Report.dotx", Description = "The file is no PowerPoint template.")]
    public async Task APathWhichCannotBeUsedPresetsNothing(string path)
    {
        using var plugin = await this.RunPluginAsync($"""CONFIG["SETTINGS"]["{FORMER_NAME}"] = "{path}" """);

        ManagedConfiguration.TryGet(x => x.SlideBuilder, x => x.PreselectedDocumentTemplate, out var configMeta);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.PreselectedDocumentTemplate, Is.EqualTo(USER_TEMPLATE_ID));
            Assert.That(configMeta.IsLocked, Is.False);
            Assert.That(configMeta.EditableDefaultByConfigPluginId, Is.EqualTo(Guid.Empty));
            Assert.That(this.DocumentTemplates, Is.Empty);
        }
    }

    [Test]
    public async Task AnEmptyPathPresetsNoTemplate()
    {
        using var plugin = await this.RunPluginAsync($"""CONFIG["SETTINGS"]["{FORMER_NAME}"] = "" """);

        ManagedConfiguration.TryGet(x => x.SlideBuilder, x => x.PreselectedDocumentTemplate, out var configMeta);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.PreselectedDocumentTemplate, Is.Empty);
            Assert.That(configMeta.IsLocked, Is.False);
            Assert.That(configMeta.EditableDefaultByConfigPluginId, Is.EqualTo(PLUGIN_ID));
            Assert.That(this.DocumentTemplates, Is.Empty);
        }
    }

    /// <summary>
    /// AI Studio checks a plugin in a dry run before it starts it, and starts it again whenever its configuration changes.
    /// </summary>
    [Test]
    public async Task EveryRunOfThePluginGivesTheSameDocumentTemplate()
    {
        using var plugin = await this.LoadPluginAsync($"""CONFIG["SETTINGS"]["{FORMER_NAME}"] = "{TEMPLATE_PATH}" """);
        await plugin.InitializeAsync(true);
        await plugin.InitializeAsync(false);
        await plugin.InitializeAsync(false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.DocumentTemplates.Select(documentTemplate => documentTemplate.Id), Is.EquivalentTo(new[] { IMPLICIT_TEMPLATE_ID }));
            Assert.That(plugin.ConfigObjects.Count(configObject => configObject.Type is PluginConfigurationObjectType.DOCUMENT_TEMPLATE), Is.EqualTo(1));
            Assert.That(this.PreselectedDocumentTemplate, Is.EqualTo(IMPLICIT_TEMPLATE_ID));
        }
    }

    [Test]
    public async Task TheDocumentTemplateGoesWhenThePluginNoLongerSetsThePath()
    {
        using (await this.RunPluginAsync($"""CONFIG["SETTINGS"]["{FORMER_NAME}"] = "{TEMPLATE_PATH}" """))
            Assume.That(this.DocumentTemplates, Has.Count.EqualTo(1));

        using var updatedPlugin = await this.RunPluginAsync();
        var wasChanged = await PluginConfigurationObjectDescriptors.DOCUMENT_TEMPLATE.CleanLeftOverAsync([new PluginMetadata(updatedPlugin, this.pluginDirectory)], new HashSet<Guid>(), new HashSet<Guid>(), updatedPlugin.ConfigObjects.ToList());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(wasChanged, Is.True);
            Assert.That(this.DocumentTemplates, Is.Empty);
        }
    }

    [Test]
    public void TheTablesOfThePluginStayAsTheyWere()
    {
        var documentTemplatesTable = new LuaTable();
        var settingsTable = new LuaTable { [FORMER_NAME] = TEMPLATE_PATH };
        var mainTable = new LuaTable { ["DOCUMENT_TEMPLATES"] = documentTemplatesTable, ["SETTINGS"] = settingsTable };

        var resolvedMainTable = mainTable;
        var resolvedSettingsTable = settingsTable;
        FormerSlideTemplatePath.Resolve(ref resolvedMainTable, ref resolvedSettingsTable, PLUGIN_ID, "Configuration for the tests", this.pluginDirectory, false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(resolvedSettingsTable[CURRENT_NAME].Read<string>(), Is.EqualTo(IMPLICIT_TEMPLATE_ID));
            Assert.That(resolvedSettingsTable.TryGetValue(FORMER_NAME, out _), Is.False);
            Assert.That(resolvedMainTable["DOCUMENT_TEMPLATES"].Read<LuaTable>().ArrayLength, Is.EqualTo(1));
            Assert.That(settingsTable[FORMER_NAME].Read<string>(), Is.EqualTo(TEMPLATE_PATH));
            Assert.That(settingsTable.TryGetValue(CURRENT_NAME, out _), Is.False);
            Assert.That(documentTemplatesTable.ArrayLength, Is.Zero);
            Assert.That(mainTable["DOCUMENT_TEMPLATES"].Read<LuaTable>(), Is.SameAs(documentTemplatesTable));
        }
    }

    private string PreselectedDocumentTemplate => this.settingsManager.ConfigurationData.SlideBuilder.PreselectedDocumentTemplate;

    private List<DocumentTemplate> DocumentTemplates => this.settingsManager.ConfigurationData.DocumentTemplates;

    /// <summary>
    /// Writes the Lua line which adds a document template to those of the plugin.
    /// </summary>
    private static string DocumentTemplateLine(string id, string name, string path) => $$"""CONFIG["DOCUMENT_TEMPLATES"][#CONFIG["DOCUMENT_TEMPLATES"]+1] = { ["Id"] = "{{id}}", ["Name"] = "{{name}}", ["FilePath"] = "{{path}}" }""";

    /// <summary>
    /// Loads a configuration plugin from the plugin directory of the test and applies it the way AI Studio does when
    /// the plugin starts.
    /// </summary>
    /// <param name="configLines">The Lua lines which set the settings and add document templates.</param>
    /// <returns>The started configuration plugin.</returns>
    private async Task<PluginConfiguration> RunPluginAsync(params string[] configLines)
    {
        var plugin = await this.LoadPluginAsync(configLines);
        await plugin.InitializeAsync(false);
        return plugin;
    }

    /// <summary>
    /// Loads a configuration plugin from the plugin directory of the test, without starting it.
    /// </summary>
    /// <param name="configLines">The Lua lines which set the settings and add document templates.</param>
    /// <returns>The loaded configuration plugin.</returns>
    private async Task<PluginConfiguration> LoadPluginAsync(params string[] configLines)
    {
        var code = new StringBuilder($$"""
            ID = "{{PLUGIN_ID}}"
            NAME = "Configuration for the tests"
            DESCRIPTION = "A configuration plugin which gives the Slide Assistant a template by its path."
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
            CONFIG["SETTINGS"] = {}

            """);

        foreach (var configLine in configLines)
            code.AppendLineLF(configLine);

        var plugin = await PluginFactory.Load(this.pluginDirectory, code.ToString());
        if (plugin is not PluginConfiguration { IsValid: true } configurationPlugin)
        {
            var issues = string.Join(" ", plugin.Issues);
            plugin.Dispose();
            throw new InvalidOperationException($"The code of this test did not produce a valid configuration plugin: {issues}");
        }

        return configurationPlugin;
    }
}