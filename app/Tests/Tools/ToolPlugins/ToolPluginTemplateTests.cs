using System.Runtime.CompilerServices;
using System.Text.Json;

using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.PluginSystem.ToolPlugins;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolPlugins;

/// <summary>
/// Checks the template of a tool plugin in Plugins/tools, which authors copy to start their own.
/// </summary>
/// <remarks>
/// The tests do what the README tells an author to do: they copy the folder and replace the
/// placeholders. A change of the contract which breaks the template therefore shows here, and not only
/// with the first author who tries it.
/// </remarks>
[TestFixture]
public sealed class ToolPluginTemplateTests
{
    private string testDirectory = string.Empty;
    private string pluginDirectory = string.Empty;

    [SetUp]
    public void CopyTemplate()
    {
        // The module loader of the first run only works inside a base directory, see PluginModuleLoadingTests:
        this.testDirectory = Path.Combine(Path.GetTempPath(), $"ai-studio-tool-plugin-template-{Guid.NewGuid():N}");
        this.pluginDirectory = Path.Combine(this.testDirectory, "plugin");

        var templateDirectory = TemplateDirectory();
        foreach (var filePath in Directory.EnumerateFiles(templateDirectory, "*", SearchOption.AllDirectories))
        {
            var targetPath = Path.Combine(this.pluginDirectory, Path.GetRelativePath(templateDirectory, filePath));
            Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
            File.Copy(filePath, targetPath);
        }
    }

    [TearDown]
    public void RemoveTemplate()
    {
        try
        {
            Directory.Delete(this.testDirectory, true);
        }
        catch (IOException)
        {
            // A temporary directory we could not remove says nothing about the code under test.
        }
    }

    [Test]
    public async Task TheTemplateLoadsOnceItsPlaceholdersAreReplaced()
    {
        var plugin = await this.LoadFilledInAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Manifest.Tools.Select(tool => tool.Id), Is.EqualTo(new[] { "acme_glossary__list_terms", "acme_glossary__look_up_term" }));
            Assert.That(plugin.Manifest.Collections.Select(collection => collection.Id), Is.EqualTo(new[] { "acme_glossary__glossary" }));
            Assert.That(plugin.Manifest.Permissions, Is.Empty, "This version of AI Studio offers no kind of permission.");
            Assert.That(plugin.Snapshot.FileHashes.Keys, Does.Contain("README.md"), "The README says that the hash covers it.");
        }
    }

    [Test]
    public async Task TheTemplateDoesNotLoadWithItsPlaceholders()
    {
        var plugin = await this.LoadAsync();

        Assert.That(plugin.IsValid, Is.False, "Two copies of the template would otherwise share one ID.");
    }

    [TestCase("""{ "term": "travel" }""", "Travel request", TestName = "A part of a name, in another case")]
    [TestCase("""{ "term": " cab " }""", "Change board", TestName = "Another name, with spaces around it")]
    [TestCase("""{ "term": "Jour", "area": "GENERAL" }""", "Jour fixe", TestName = "A name in its area")]
    public async Task TheToolFindsATerm(string argumentsJson, string expectedName)
    {
        var result = await RunAsync(await this.LoadFilledInAsync(), "look_up_term", argumentsJson);

        Assert.That(result.JsonContent?["terms"]?.AsArray().Select(term => term?["name"]?.GetValue<string>()), Is.EqualTo(new[] { expectedName }));
    }

    [Test]
    public async Task ATermWithAPageNamesItAsASource()
    {
        var result = await RunAsync(await this.LoadFilledInAsync(), "look_up_term", """{ "term": "Travel request" }""");

        Assert.That(result.Sources.Select(source => source.URL), Is.EqualTo(new[] { "https://intranet.example.org/travel-request" }));
    }

    [TestCase("""{ "term": "Jour", "area": "IT" }""", TestName = "A term of another area")]
    [TestCase("""{ "term": "%a+(" }""", TestName = "Characters of a Lua pattern")]
    [TestCase("""{ "term": "Straße 日本" }""", TestName = "A term the glossary lacks")]
    [TestCase("""{ "term": " " }""", TestName = "Only a space")]
    public async Task ATermWhichIsMissingIsNoError(string argumentsJson)
    {
        var result = await RunAsync(await this.LoadFilledInAsync(), "look_up_term", argumentsJson);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.TextContent, Does.StartWith("The glossary has no such term."));
            Assert.That(result.JsonContent, Is.Null);
        }
    }

    [TestCase("{}", 4)]
    [TestCase("""{ "area": "ADMINISTRATION" }""", 2)]
    public async Task TheToolListsTheTerms(string argumentsJson, int expectedCount)
    {
        var result = await RunAsync(await this.LoadFilledInAsync(), "list_terms", argumentsJson);

        Assert.That(result.JsonContent?["terms"]?.AsArray(), Has.Count.EqualTo(expectedCount));
    }

    /// <summary>
    /// The README asks authors to name every argument, so the template does.
    /// </summary>
    [Test]
    public async Task EveryArgumentHasItsSentence()
    {
        var plugin = await this.LoadFilledInAsync();

        using (Assert.EnterMultipleScope())
        {
            foreach (var tool in plugin.Manifest.Tools)
                Assert.That(tool.Confirmation.SelectMany(sentence => sentence.ParameterNames), Is.EquivalentTo(tool.Parameters.PropertyNames), tool.Key);
        }
    }

    private async Task<PluginTools> LoadFilledInAsync()
    {
        var mainFile = Path.Combine(this.pluginDirectory, "plugin.lua");
        var code = await File.ReadAllTextAsync(mainFile);
        code = code
            .Replace("00000000-0000-0000-0000-000000000000", "b7a4c1d2-5e6f-4a3b-9c8d-1f2e3a4b5c6d", StringComparison.Ordinal)
            .Replace("<Any internal Git repository>", "https://git.example.org/glossary", StringComparison.Ordinal);

        await File.WriteAllTextAsync(mainFile, code);
        var plugin = await this.LoadAsync();
        Assert.That(plugin, Is.TypeOf<PluginTools>(), string.Join(" ", plugin.Issues));
        Assert.That(plugin.IsValid, Is.True, string.Join(" ", plugin.Issues));
        return (PluginTools)plugin;
    }

    private async Task<PluginBase> LoadAsync() => await PluginFactory.Load(this.pluginDirectory, await File.ReadAllTextAsync(Path.Combine(this.pluginDirectory, "plugin.lua")), this.testDirectory);

    private static async Task<ToolExecutionResult> RunAsync(PluginTools plugin, string toolKey, string argumentsJson)
    {
        var tool = plugin.Manifest.Tools.Single(tool => tool.Key == toolKey);
        var scope = ToolPluginCallScope.Create(plugin.Name, plugin.Manifest, tool, new Dictionary<string, string>(), "call-1", "en-US", CancellationToken.None);
        using var document = JsonDocument.Parse(argumentsJson);
        var runtime = new ToolPluginRuntime(new ToolPluginCapabilities([]), NullLogger<ToolPluginRuntime>.Instance);
        return await runtime.ExecuteAsync(plugin.Snapshot, document.RootElement.Clone(), scope);
    }

    private static string TemplateDirectory([CallerFilePath] string sourceFilePath = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "..", "..", "..", "MindWork AI Studio", "Plugins", "tools"));
}