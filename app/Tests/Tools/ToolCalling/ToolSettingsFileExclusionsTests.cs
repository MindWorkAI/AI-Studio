using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks the settings field which holds a list of excluded files and folders: what the settings dialog
/// shows for it, what a tool reads from it, and when the list keeps the tool from running.
/// </summary>
/// <remarks>
/// Unlike other fields, an empty list is not the default: the user or the organization may want a tool
/// to exclude nothing beyond what is always left out. Only a list which was never set is the default.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ToolSettingsFileExclusionsTests : ToolRegistryTestBase
{
    private const string EXCLUSIONS = "exclusions";
    private const string OTHER_SETTING = "note";
    private const string TOOL_DEFAULT = "node_modules/; *.min.js";
    private const string USER_LIST = "*finanzen*/; *finanzen*; *Präsentation*; Ärger ß € é ø ş ł ж 日本 한/";

    [Test]
    public void TheFieldIsAnOptionalListAndNoSecret()
    {
        var schema = ToolSettingsSchemaBuilder.Create().OptionalFileExclusions(EXCLUSIONS).Build();
        var field = schema.Properties[EXCLUSIONS];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(field.IsFileExclusionList, Is.True);
            Assert.That(field.Secret, Is.False, "The list belongs into the settings file, where an organization can see and export it.");
            Assert.That(field.IsAPIKey, Is.False);
            Assert.That(field.GetOptions(), Is.Empty, "The dialog shows the exclusion editor, not a choice.");
            Assert.That(schema.Required, Does.Not.Contain(EXCLUSIONS));
        }
    }

    [Test]
    public void AListWhichWasNeverSetIsTheDefaultOfTheTool()
    {
        var exclusions = ToolSettingsValueParser.ReadFileExclusions(new Dictionary<string, string>(), EXCLUSIONS, TOOL_DEFAULT);
        Assert.That(exclusions, Is.EqualTo(new[] { "node_modules/", "*.min.js" }));
    }

    [TestCase("")]
    [TestCase("  ")]
    public void AListSavedEmptyExcludesNothing(string savedList)
    {
        var exclusions = ToolSettingsValueParser.ReadFileExclusions(new Dictionary<string, string> { [EXCLUSIONS] = savedList }, EXCLUSIONS, TOOL_DEFAULT);
        Assert.That(exclusions, Is.Empty, "An empty list never falls back to the default.");
    }

    [Test]
    public void AListWhichWasSetIsReadAsItIs()
    {
        var exclusions = ToolSettingsValueParser.ReadFileExclusions(new Dictionary<string, string> { [EXCLUSIONS] = USER_LIST }, EXCLUSIONS, TOOL_DEFAULT);
        Assert.That(exclusions, Is.EqualTo(FileExclusions.Parse(USER_LIST)));
    }

    [Test]
    public void TheDialogShowsTheDefaultOfAListWhichWasNeverSet()
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        ToolSettingsService.AddDefaultFileExclusions([CatalogTool(ExclusionTool(TOOL_DEFAULT))], values);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(values[EXCLUSIONS], Is.EqualTo(TOOL_DEFAULT));
            Assert.That(values.ContainsKey(OTHER_SETTING), Is.False, "Every other field keeps its empty value, which stands for its default.");
        }
    }

    [TestCase("")]
    [TestCase(USER_LIST)]
    public void TheDialogKeepsAListWhichWasSet(string savedList)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal) { [EXCLUSIONS] = savedList };

        ToolSettingsService.AddDefaultFileExclusions([CatalogTool(ExclusionTool(TOOL_DEFAULT))], values);

        Assert.That(values[EXCLUSIONS], Is.EqualTo(savedList));
    }

    [Test]
    public void ForAToolWithoutADefaultTheDialogShowsAnEmptyList()
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        ToolSettingsService.AddDefaultFileExclusions([CatalogTool(ExclusionTool(defaultList: null))], values);

        Assert.That(values[EXCLUSIONS], Is.Empty);
    }

    [Test]
    public void TheFirstToolDeclaringTheListDecidesAboutItsDefault()
    {
        var first = CatalogTool(ExclusionTool(TOOL_DEFAULT));
        var second = CatalogTool(ExclusionTool("*.log", toolId: "second_tool"));
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        ToolSettingsService.AddDefaultFileExclusions([first, second], values);

        Assert.That(values[EXCLUSIONS], Is.EqualTo(TOOL_DEFAULT));
    }

    [Test]
    public async Task AListSavedEmptyIsReadAgainAsEmpty()
    {
        var tool = ExclusionTool(TOOL_DEFAULT);
        var service = this.CreateToolSettingsService();

        await service.SaveSettingsAsync(tool.GetDefinition(), new Dictionary<string, string> { [EXCLUSIONS] = string.Empty });
        var values = await service.GetSettingsAsync(tool.GetDefinition());
        ToolSettingsService.AddDefaultFileExclusions([CatalogTool(tool)], values);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(values[EXCLUSIONS], Is.Empty, "The dialog shows the empty list the user saved, not the default.");
            Assert.That(ToolSettingsValueParser.ReadFileExclusions(values, EXCLUSIONS, TOOL_DEFAULT), Is.Empty);
        }
    }

    [Test]
    public async Task AListTheOrganizationLockedWinsAndCannotBeSaved()
    {
        const string LOCKED_LIST = "*finanzen*/";
        var tool = ExclusionTool(TOOL_DEFAULT);
        var service = this.CreateToolSettingsService();
        this.SettingsManager.ConfigurationData.Tools.LockedToolSettings[$"{TOOL_ID}.{EXCLUSIONS}"] = LOCKED_LIST;

        await service.SaveSettingsAsync(tool.GetDefinition(), new Dictionary<string, string> { [EXCLUSIONS] = string.Empty });
        var values = await service.GetSettingsAsync(tool.GetDefinition());
        ToolSettingsService.AddDefaultFileExclusions([CatalogTool(tool)], values);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(service.IsFieldLocked(tool.GetDefinition(), EXCLUSIONS), Is.True, "The dialog disables the editor.");
            Assert.That(values[EXCLUSIONS], Is.EqualTo(LOCKED_LIST));
            Assert.That(this.SettingsManager.ConfigurationData.Tools.Settings[TOOL_ID].ContainsKey(EXCLUSIONS), Is.False, "Nothing the user sent replaces the list of the organization.");
        }
    }

    [Test]
    public async Task TheDialogShowsAListTheOrganizationSuggests()
    {
        const string SUGGESTED_LIST = "*.log";
        var tool = ExclusionTool(TOOL_DEFAULT);
        this.SettingsManager.ConfigurationData.Tools.DefaultToolSettings[$"{TOOL_ID}.{EXCLUSIONS}"] = SUGGESTED_LIST;

        var values = await this.CreateToolSettingsService().GetSettingsAsync(tool.GetDefinition());
        ToolSettingsService.AddDefaultFileExclusions([CatalogTool(tool)], values);

        Assert.That(values[EXCLUSIONS], Is.EqualTo(SUGGESTED_LIST));
    }

    [TestCase(":text:")]
    [TestCase("Finanzen/2025/")]
    [TestCase("**/*.pdf")]
    public async Task ABrokenListKeepsTheToolFromRunning(string brokenList)
    {
        var tool = ExclusionTool(TOOL_DEFAULT);

        var state = await this.CreateToolSettingsService().ValidateSettingsAsync(tool.GetDefinition(), new Dictionary<string, string> { [EXCLUSIONS] = brokenList }, tool);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(state.IsConfigured, Is.False, "A tool which ignored part of the list would find what it must not.");
            Assert.That(state.Message, Does.Contain(EXCLUSIONS), "The message names the field.");
            Assert.That(state.Message, Does.Contain(FileExclusions.Validate(brokenList)), "The message says what is wrong.");
        }
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(USER_LIST)]
    public async Task AValidListLetsTheToolRun(string? list)
    {
        var tool = ExclusionTool(TOOL_DEFAULT);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (list is not null)
            values[EXCLUSIONS] = list;

        var state = await this.CreateToolSettingsService().ValidateSettingsAsync(tool.GetDefinition(), values, tool);

        Assert.That(state.IsConfigured, Is.True);
    }

    /// <summary>
    /// A tool with a list of excluded files and folders and one other optional field.
    /// </summary>
    /// <param name="defaultList">The default of the list; null for none.</param>
    /// <param name="toolId">The ID of the tool.</param>
    private static TestTool ExclusionTool(string? defaultList, string toolId = TOOL_ID)
    {
        var defaults = new Dictionary<string, string>(StringComparer.Ordinal);
        if (defaultList is not null)
            defaults[EXCLUSIONS] = defaultList;

        return new TestTool(Definition(toolId) with
        {
            SettingsSchema = ToolSettingsSchemaBuilder.Create().OptionalFileExclusions(EXCLUSIONS).Optional(OTHER_SETTING).Build(),
        })
        {
            SettingsFieldDefaults = defaults,
        };
    }

    private static ToolCatalogTool CatalogTool(TestTool tool) => new(tool.GetDefinition(), tool, new ToolConfigurationState { IsConfigured = true });
}