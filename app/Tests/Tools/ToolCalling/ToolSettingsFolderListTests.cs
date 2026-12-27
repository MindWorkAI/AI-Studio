using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks the settings field which holds a list of folders: what the settings dialog shows for it, what a tool
/// reads from it, and when the list keeps the tool from running.
/// </summary>
/// <remarks>
/// As with a list of excluded files and folders, an empty list is not the default: the user or the organization
/// may want a tool to have no folder of its own. Only a list which was never set is the default.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ToolSettingsFolderListTests : ToolRegistryTestBase
{
    private const string FOLDERS = "folders";
    private const string OTHER_SETTING = "note";
    private const string TOOL_DEFAULT = "~";
    private const string USER_LIST = "~/Projekte ä ß 日本; C:\\_Data; %USERPROFILE%\\Documents; /Users/Shared/Ma\u0308rz";

    [Test]
    public void TheFieldIsAnOptionalListAndNoSecret()
    {
        var schema = ToolSettingsSchemaBuilder.Create().OptionalFolderList(FOLDERS).Build();
        var field = schema.Properties[FOLDERS];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(field.IsFolderList, Is.True);
            Assert.That(field.IsFileExclusionList, Is.False);
            Assert.That(field.Secret, Is.False, "The list belongs into the settings file, where an organization can see and export it.");
            Assert.That(field.GetOptions(), Is.Empty, "The dialog shows the folder list editor, not a choice.");
            Assert.That(schema.Required, Does.Not.Contain(FOLDERS));
        }
    }

    [Test]
    public void AListWhichWasNeverSetIsTheDefaultOfTheTool() =>
        Assert.That(ToolSettingsValueParser.ReadFolderList(new Dictionary<string, string>(), FOLDERS, TOOL_DEFAULT), Is.EqualTo(new[] { "~" }));

    [TestCase("")]
    [TestCase("  ")]
    public void AListSavedEmptyNamesNoFolder(string savedList) =>
        Assert.That(ToolSettingsValueParser.ReadFolderList(new Dictionary<string, string> { [FOLDERS] = savedList }, FOLDERS, TOOL_DEFAULT), Is.Empty, "An empty list never falls back to the default.");

    [Test]
    public void AListWhichWasSetIsReadWithItsPlaceholders() =>
        Assert.That(ToolSettingsValueParser.ReadFolderList(new Dictionary<string, string> { [FOLDERS] = USER_LIST }, FOLDERS, TOOL_DEFAULT), Is.EqualTo(FolderList.Parse(USER_LIST)), "FolderList.Resolve finds the folders, on the computer which runs the tool.");

    [Test]
    public void TheDialogShowsTheDefaultOfAListWhichWasNeverSet()
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        ToolSettingsService.AddDefaultLists([CatalogTool(FolderListTool(TOOL_DEFAULT))], values);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(values[FOLDERS], Is.EqualTo(TOOL_DEFAULT), "The editor shows the home folder rather than an empty list.");
            Assert.That(values.ContainsKey(OTHER_SETTING), Is.False, "Every other field keeps its empty value, which stands for its default.");
        }
    }

    [TestCase("")]
    [TestCase(USER_LIST)]
    public void TheDialogKeepsAListWhichWasSet(string savedList)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal) { [FOLDERS] = savedList };

        ToolSettingsService.AddDefaultLists([CatalogTool(FolderListTool(TOOL_DEFAULT))], values);

        Assert.That(values[FOLDERS], Is.EqualTo(savedList));
    }

    [Test]
    public async Task AListTheOrganizationLockedWinsAndCannotBeSaved()
    {
        const string LOCKED_LIST = @"C:\_Data; %USERPROFILE%\Documents";
        var tool = FolderListTool(TOOL_DEFAULT);
        var service = this.CreateToolSettingsService();
        this.SettingsManager.ConfigurationData.Tools.LockedToolSettings[$"{TOOL_ID}.{FOLDERS}"] = LOCKED_LIST;

        await service.SaveSettingsAsync(tool.GetDefinition(), new Dictionary<string, string> { [FOLDERS] = "~" });
        var values = await service.GetSettingsAsync(tool.GetDefinition());
        ToolSettingsService.AddDefaultLists([CatalogTool(tool)], values);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(service.IsFieldLocked(tool.GetDefinition(), FOLDERS), Is.True, "The dialog disables the editor.");
            Assert.That(values[FOLDERS], Is.EqualTo(LOCKED_LIST));
        }
    }

    [TestCase("Documents")]
    [TestCase("~; ./Projekte")]
    [TestCase(@"Daten\%USERNAME%")]
    public async Task AnEntryWithoutAFullPathKeepsTheToolFromRunning(string brokenList)
    {
        var tool = FolderListTool(TOOL_DEFAULT);

        var state = await this.CreateToolSettingsService().ValidateSettingsAsync(tool.GetDefinition(), new Dictionary<string, string> { [FOLDERS] = brokenList }, tool);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(state.IsConfigured, Is.False, "A relative entry would depend on where AI Studio happens to run.");
            Assert.That(state.Message, Does.Contain(FOLDERS), "The message names the field.");
            Assert.That(state.Message, Does.Contain(FolderList.Validate(brokenList)), "The message says what is wrong.");
        }
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(USER_LIST)]
    public async Task AValidListLetsTheToolRun(string? list)
    {
        var tool = FolderListTool(TOOL_DEFAULT);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (list is not null)
            values[FOLDERS] = list;

        var state = await this.CreateToolSettingsService().ValidateSettingsAsync(tool.GetDefinition(), values, tool);

        Assert.That(state.IsConfigured, Is.True, "A path of another system names no folder there, but an organization may write one list for all of its computers.");
    }

    [Test]
    public async Task AListTheToolHidesKeepsNoToolFromRunning()
    {
        var tool = new FindFilesTool(null!, null!, null!, NullLogger<FindFilesTool>.Instance);
        var service = this.CreateToolSettingsService();

        var hidden = await service.ValidateSettingsAsync(tool.GetDefinition(), new Dictionary<string, string> { ["searchScope"] = nameof(FileSearchScope.CHAT_FOLDERS_ONLY), ["fixedFolders"] = "Documents" }, tool);
        var shown = await service.ValidateSettingsAsync(tool.GetDefinition(), new Dictionary<string, string> { ["fixedFolders"] = "Documents" }, tool);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(hidden.IsConfigured, Is.True, "A hidden list takes no effect, and the user could not correct it.");
            Assert.That(shown.IsConfigured, Is.False);
        }
    }

    /// <summary>
    /// A tool with a list of folders and one other optional field.
    /// </summary>
    /// <param name="defaultList">The default of the list.</param>
    private static TestTool FolderListTool(string defaultList) => new(Definition() with
    {
        SettingsSchema = ToolSettingsSchemaBuilder.Create().OptionalFolderList(FOLDERS).Optional(OTHER_SETTING).Build(),
    })
    {
        SettingsFieldDefaults = new Dictionary<string, string>(StringComparer.Ordinal) { [FOLDERS] = defaultList },
    };

    private static ToolCatalogTool CatalogTool(TestTool tool) => new(tool.GetDefinition(), tool, new ToolConfigurationState { IsConfigured = true });
}