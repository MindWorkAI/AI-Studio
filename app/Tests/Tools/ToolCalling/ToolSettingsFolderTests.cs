using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks the settings field which holds exactly one folder: what the settings dialog shows for it, and which values keep
/// the tool from running.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class ToolSettingsFolderTests : ToolRegistryTestBase
{
    private const string FOLDER = "folder";

    [Test]
    public void TheFieldIsAnOptionalFolderAndNoList()
    {
        var schema = ToolSettingsSchemaBuilder.Create().OptionalFolder(FOLDER).Build();
        var field = schema.Properties[FOLDER];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(field.IsFolder, Is.True);
            Assert.That(field.IsFolderList, Is.False);
            Assert.That(field.IsFileExclusionList, Is.False);
            Assert.That(field.Secret, Is.False, "The folder belongs into the settings file, where an organization can see and export it.");
            Assert.That(schema.Required, Does.Not.Contain(FOLDER));
        }
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("~/Documents/AI Studio")]
    [TestCase(@"%USERPROFILE%\Documents\Ablage ä ß 日本")]
    [TestCase("/Users/Shared/Ma\u0308rz")]
    public async Task OneFolderOfAnySystemLetsTheToolRun(string? folder)
    {
        var state = await this.ValidateAsync(folder);

        Assert.That(state.IsConfigured, Is.True, state.Message);
    }

    [TestCase("Documents")]
    [TestCase("./Ablage")]
    [TestCase("~/Ablage; ~/Documents")]
    public async Task AnythingElseKeepsTheToolFromRunning(string folder)
    {
        var state = await this.ValidateAsync(folder);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(state.IsConfigured, Is.False);
            Assert.That(state.Message, Does.Contain(FOLDER), "The message names the field.");
        }
    }

    [Test]
    public void TheDialogLeavesAnUnsetFolderUnset()
    {
        var tool = Tool();
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        ToolSettingsService.AddDefaultLists([new ToolCatalogTool(tool.GetDefinition(), tool, new ToolConfigurationState { IsConfigured = true })], values);

        Assert.That(values, Is.Empty, "The default follows the computer, so nothing stores it, see FolderEditor.");
    }

    private static TestTool Tool() => new(Definition() with { SettingsSchema = ToolSettingsSchemaBuilder.Create().OptionalFolder(FOLDER).Build() })
    {
        SettingsFieldDefaults = new Dictionary<string, string>(StringComparer.Ordinal) { [FOLDER] = "~/Documents/AI Studio" },
    };

    private Task<ToolConfigurationState> ValidateAsync(string? folder)
    {
        var tool = Tool();
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (folder is not null)
            values[FOLDER] = folder;

        return this.CreateToolSettingsService().ValidateSettingsAsync(tool.GetDefinition(), values, tool);
    }
}