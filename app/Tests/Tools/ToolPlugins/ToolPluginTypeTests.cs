using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.PluginSystem.ToolPlugins;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolPlugins;

/// <summary>
/// Checks that AI Studio knows tool plugins as a plugin type of their own.
/// </summary>
/// <remarks>
/// A tool plugin loads like any other plugin, but the plugin page shows it only while the preview
/// of tool plugins is switched on. Without the preview, nobody sees one, and nothing stored about it
/// is touched.
/// </remarks>
[TestFixture]
public sealed class ToolPluginTypeTests
{
    private static readonly Guid PLUGIN_ID = Guid.Parse("8d2f4a6c-1e3b-4c5d-9a7f-6b8e0c2d4f1a");

    [Test]
    public async Task AToolPluginLoadsAsSuch()
    {
        using var plugin = await PluginFactory.Load(null, $$"""
            ID = "{{PLUGIN_ID}}"
            NAME = "Tools for the tests"
            DESCRIPTION = "A tool plugin with a single tool."
            VERSION = "1.0.0"
            TYPE = "TOOL"
            AUTHORS = {"MindWork AI"}
            SUPPORT_CONTACT = "MindWork AI"
            SOURCE_URL = "https://github.com/MindWorkAI/AI-Studio"
            CATEGORIES = {"CORE"}
            TARGET_GROUPS = {"EVERYONE"}
            IS_MAINTAINED = true
            DEPRECATION_MESSAGE = ""
            NAMESPACE = "tests"
            COLLECTIONS = {
                greetings = { Name = "Greetings", Description = "Greets.", DescriptionForLLM = "Greets.", Tools = { "greet" } },
            }
            TOOLS = {
                greet = {
                    Title = "Greet", Description = "Greets.", DescriptionForLLM = "Greets.",
                    Confirmation = "The AI wants to greet.", Effect = "READ",
                    Execute = function(args, ctx) return "Hello" end,
                },
            }
            """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin, Is.TypeOf<PluginTools>(), string.Join(" ", plugin.Issues));
            Assert.That(plugin.IsValid, Is.True, string.Join(" ", plugin.Issues));
            Assert.That(plugin.Type, Is.EqualTo(PluginType.TOOL));
            Assert.That(plugin.Id, Is.EqualTo(PLUGIN_ID));
        }
    }

    [Test]
    public void ToolPluginsLiveInADirectoryOfTheirOwn()
    {
        var directoriesOfOtherTypes = Enum.GetValues<PluginType>()
            .Where(type => type is not (PluginType.NONE or PluginType.TOOL))
            .Select(type => type.Directory);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PluginType.TOOL.Directory, Is.EqualTo("tools"));
            Assert.That(directoriesOfOtherTypes, Does.Not.Contain(PluginType.TOOL.Directory), "An installed tool plugin would land among the plugins of another type.");
        }
    }

    [Test]
    public void ThePluginPageHidesToolPluginsWithoutThePreview()
    {
        var settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);

        Assert.That(PluginType.TOOL.IsShownOnPluginPage(settingsManager), Is.False);
    }

    [Test]
    public void ThePluginPageShowsToolPluginsWithThePreview()
    {
        var settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
        settingsManager.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_TOOL_PLUGINS_2026);

        Assert.That(PluginType.TOOL.IsShownOnPluginPage(settingsManager), Is.True);
    }

    [TestCase(PluginType.LANGUAGE)]
    [TestCase(PluginType.ASSISTANT)]
    [TestCase(PluginType.CONFIGURATION)]
    [TestCase(PluginType.THEME)]
    [TestCase(PluginType.MODEL)]
    public void ThePreviewOfToolPluginsHidesNoOtherType(PluginType type)
    {
        var settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);

        Assert.That(type.IsShownOnPluginPage(settingsManager), Is.True);
    }
}