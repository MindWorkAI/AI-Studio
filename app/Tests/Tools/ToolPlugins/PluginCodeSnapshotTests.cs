using System.Text;

using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.PluginSystem.ToolPlugins;

using SharedTools;

namespace AIStudio.Tests.Tools.ToolPlugins;

/// <summary>
/// Checks the snapshot a tool plugin runs from: what it reads, what it refuses, and that it holds
/// exactly what its hash covers.
/// </summary>
/// <remarks>
/// A tool plugin is approved by its hash. It must therefore never run code which the hash does not
/// cover, also not when its files change while it loads.
/// </remarks>
[TestFixture]
public sealed class PluginCodeSnapshotTests
{
    private const string MAIN_CODE = """
        ID = "5c1e8f2a-7b3d-4a9e-8c6f-2d4b0a1e3f5c"
        NAME = "Tools for the tests"
        DESCRIPTION = "A tool plugin which keeps its tools in a module."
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
        TOOLS = require("lib/tools")
        """;

    private const string TOOLS_CODE = """
        return {
            greet = {
                Title = "Greet", Description = "Greets.", DescriptionForLLM = "Greets.",
                Confirmation = "The AI wants to greet.", Effect = "READ",
                Execute = function(args, ctx) return "Hello" end,
            },
        }
        """;

    private string testDirectory = string.Empty;
    private string pluginDirectory = string.Empty;

    [SetUp]
    public void CreatePluginDirectory()
    {
        // The module loader of the first run only works inside a base directory, see PluginModuleLoadingTests:
        this.testDirectory = Path.Combine(Path.GetTempPath(), $"ai-studio-tool-plugin-snapshot-{Guid.NewGuid():N}");
        this.pluginDirectory = Path.Combine(this.testDirectory, "plugin");
        Directory.CreateDirectory(this.pluginDirectory);
    }

    [TearDown]
    public void RemovePluginDirectory()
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

    #region Loading a tool plugin

    [Test]
    public async Task AToolPluginLoadsFromItsSnapshot()
    {
        this.WritePlugin();

        using var plugin = await PluginFactory.Load(this.pluginDirectory, MAIN_CODE, this.testDirectory);
        var toolPlugin = plugin as PluginTools;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.IsValid, Is.True, string.Join(" ", plugin.Issues));
            Assert.That(toolPlugin?.Snapshot.Hash, Is.EqualTo((await ToolPluginHash.ComputeAsync(this.pluginDirectory)).Hash), "The plugin has to run what the hash covers.");
            Assert.That(toolPlugin?.Manifest.Tools.Select(tool => tool.Id), Is.EqualTo(new[] { "tests__greet" }));
        }
    }

    [Test]
    public async Task AToolPluginWhoseMainFileChangedMeanwhileIsRefused()
    {
        this.WritePlugin();

        // The code AI Studio read first differs from the plugin.lua which the snapshot finds:
        using var plugin = await PluginFactory.Load(this.pluginDirectory, MAIN_CODE.Replace("Tools for the tests", "Changed tools"), this.testDirectory);
        var toolPlugin = plugin as PluginTools;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Issues, Does.Contain(ToolPluginIssues.ChangedWhileLoading()));
            Assert.That(toolPlugin?.Snapshot, Is.SameAs(PluginCodeSnapshot.NONE));
            Assert.That(toolPlugin?.Manifest, Is.SameAs(ToolPluginManifest.NONE));
        }
    }

    [Test]
    public async Task AToolPluginWhichRunsOnlyFromTheDiskIsRefused()
    {
        var mainCode = MAIN_CODE.Replace("require(\"lib/tools\")", "require(\"Lib/Tools\")");
        this.WritePlugin(mainCode);

        using var plugin = await PluginFactory.Load(this.pluginDirectory, mainCode, this.testDirectory);
        if (plugin is not PluginTools)
            Assert.Ignore("This file system tells upper from lower case, so the plugin does not run from the disk either.");

        Assert.That(plugin.Issues, Has.Some.StartsWith("The plugin could not run from the copy of its files"));
    }

    [Test]
    public async Task AToolPluginWithALinkIsRefused()
    {
        this.WritePlugin();
        var outside = Path.Combine(this.testDirectory, "secret.lua");
        File.WriteAllText(outside, "return 42");
        try
        {
            File.CreateSymbolicLink(Path.Combine(this.pluginDirectory, "secret.lua"), outside);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Assert.Ignore($"Creating symbolic links needs a privilege this system does not grant: {e.Message}");
        }

        using var plugin = await PluginFactory.Load(this.pluginDirectory, MAIN_CODE, this.testDirectory);

        Assert.That(plugin.Issues, Does.Contain(ToolPluginIssues.Link("secret.lua")));
    }

    #endregion

    #region Reading a snapshot

    [Test]
    public async Task TheSnapshotHasTheHashOfTheBuildCommand()
    {
        this.WritePlugin();
        File.WriteAllText(Path.Combine(this.pluginDirectory, "README.md"), "# ä ß € é ø ş ł ж 日本 한");

        var snapshot = await this.ReadSnapshotAsync();
        var hash = await ToolPluginHash.ComputeAsync(this.pluginDirectory);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(snapshot.Hash, Is.EqualTo(hash.Hash));
            Assert.That(snapshot.FileHashes, Is.EqualTo(hash.FileHashes));
        }
    }

    [Test]
    public async Task TheSnapshotKeepsTheLuaFilesOnly()
    {
        this.WritePlugin();
        File.WriteAllText(Path.Combine(this.pluginDirectory, "README.md"), "# Tools");

        var snapshot = await this.ReadSnapshotAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(snapshot.MainCode, Is.EqualTo(MAIN_CODE));
            Assert.That(snapshot.TryGetLuaFile("lib/tools.lua", out var tools), Is.True);
            Assert.That(tools, Is.EqualTo(TOOLS_CODE));
            Assert.That(snapshot.TryGetLuaFile("README.md", out _), Is.False);
            Assert.That(snapshot.FileHashes.Keys, Does.Contain("README.md"), "The hash covers every file nonetheless.");
        }
    }

    [Test]
    public async Task ASnapshotOfCodeInMemoryHasTheHashOfTheSameFiles()
    {
        this.WritePlugin();

        var snapshot = PluginCodeSnapshot.FromLuaFiles(new Dictionary<string, string> { ["plugin.lua"] = MAIN_CODE, ["lib\\tools.lua"] = TOOLS_CODE }, []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(snapshot.Hash, Is.EqualTo((await ToolPluginHash.ComputeAsync(this.pluginDirectory)).Hash));
            Assert.That(snapshot.TryGetLuaFile("lib/tools.lua", out _), Is.True);
        }
    }

    [Test]
    public void CodeInMemoryWithHalfASurrogatePairIsRefused()
    {
        var issues = new List<string>();

        var snapshot = PluginCodeSnapshot.FromLuaFiles(new Dictionary<string, string> { ["plugin.lua"] = "-- ä ß € 日本 \uD800" }, issues);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(snapshot, Is.SameAs(PluginCodeSnapshot.NONE));
            Assert.That(issues, Is.EqualTo(new[] { ToolPluginIssues.NoUtf8("plugin.lua") }));
        }
    }

    [Test]
    public async Task AByteOrderMarkIsDropped()
    {
        File.WriteAllText(Path.Combine(this.pluginDirectory, "plugin.lua"), MAIN_CODE, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        var snapshot = await this.ReadSnapshotAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(snapshot.MainCode, Is.EqualTo(MAIN_CODE), "AI Studio reads plugin.lua without the mark before it knows the type, and both have to agree.");
            Assert.That(snapshot.Hash, Is.EqualTo((await ToolPluginHash.ComputeAsync(this.pluginDirectory)).Hash), "The hash covers the bytes as they are.");
        }
    }

    [Test]
    public async Task ALuaFileWhichIsNoUtf8IsRefused()
    {
        this.WritePlugin();
        File.WriteAllBytes(Path.Combine(this.pluginDirectory, "lib", "broken.lua"), [0x72, 0x65, 0xC3, 0x28]);

        await this.AssertRefusedAsync(ToolPluginIssues.NoUtf8("lib/broken.lua"));
    }

    [Test]
    public async Task ALuaFileAtTheLimitIsRead()
    {
        this.WritePlugin();
        File.WriteAllText(Path.Combine(this.pluginDirectory, "large.lua"), new string('-', (int)ToolPluginFileLimits.MAX_LUA_FILE_SIZE));

        var snapshot = await this.ReadSnapshotAsync();

        Assert.That(snapshot.TryGetLuaFile("large.lua", out _), Is.True);
    }

    [Test]
    public async Task ALuaFileBeyondTheLimitIsRefused()
    {
        this.WritePlugin();
        File.WriteAllText(Path.Combine(this.pluginDirectory, "large.lua"), new string('-', (int)ToolPluginFileLimits.MAX_LUA_FILE_SIZE + 1));

        await this.AssertRefusedAsync(ToolPluginIssues.LuaFileTooLarge("large.lua", ToolPluginFileLimits.MAX_LUA_FILE_SIZE + 1));
    }

    [Test]
    public async Task TooMuchLuaIsRefused()
    {
        var fileCount = (int)(ToolPluginFileLimits.MAX_LUA_SIZE / ToolPluginFileLimits.MAX_LUA_FILE_SIZE) + 1;
        for (var index = 0; index < fileCount; index++)
            File.WriteAllText(Path.Combine(this.pluginDirectory, $"part{index}.lua"), new string('-', (int)ToolPluginFileLimits.MAX_LUA_FILE_SIZE));

        await this.AssertRefusedAsync(ToolPluginIssues.LuaTooLarge(fileCount * ToolPluginFileLimits.MAX_LUA_FILE_SIZE));
    }

    [Test]
    public async Task TooManyFilesAreRefused()
    {
        this.WritePlugin();
        var fileCount = ToolPluginFileLimits.MAX_FILES * 4;
        for (var index = 0; index < fileCount; index++)
            File.WriteAllText(Path.Combine(this.pluginDirectory, $"note{index}.txt"), "Note");

        await this.AssertRefusedAsync(ToolPluginIssues.TooManyFiles());
    }

    [Test]
    public async Task APluginTooLargeIsRefusedBeforeItIsRead()
    {
        this.WritePlugin();
        await using (var data = File.Create(Path.Combine(this.pluginDirectory, "data.bin")))
            data.SetLength(ToolPluginFileLimits.MAX_PLUGIN_SIZE + 1);

        await this.AssertRefusedAsync(ToolPluginIssues.PluginTooLarge(ToolPluginFileLimits.MAX_PLUGIN_SIZE + 1 + Encoding.UTF8.GetByteCount(MAIN_CODE) + Encoding.UTF8.GetByteCount(TOOLS_CODE)));
    }

    #endregion

    #region Loading modules

    [TestCase("lib/helpers", true)]
    [TestCase("Lib/Helpers", false)]
    [TestCase("lib\\helpers", false)]
    [TestCase("lib.helpers", false)]
    [TestCase("lib/helpers.lua", false)]
    [TestCase("lib/../lib/helpers", false)]
    [TestCase("/lib/helpers", false)]
    public void TheSnapshotFindsAModuleByItsExactName(string moduleName, bool exists)
    {
        var loader = new SnapshotModuleLoader(PluginCodeSnapshot.FromLuaFiles(new Dictionary<string, string> { ["plugin.lua"] = string.Empty, ["lib/helpers.lua"] = "return 42" }, []));

        Assert.That(loader.Exists(moduleName), Is.EqualTo(exists));
    }

    [Test]
    public void AModuleNameCountsInNormalizationFormC()
    {
        var loader = new SnapshotModuleLoader(PluginCodeSnapshot.FromLuaFiles(new Dictionary<string, string> { ["plugin.lua"] = string.Empty, ["lib/gr\u00F6\u00DFe.lua"] = "return 42" }, []));

        Assert.That(loader.Exists("lib/gro\u0308\u00DFe"), Is.True);
    }

    #endregion

    private async Task<PluginCodeSnapshot> ReadSnapshotAsync()
    {
        var issues = new List<string>();
        var snapshot = await PluginCodeSnapshot.ReadAsync(this.pluginDirectory, issues);
        Assert.That(issues, Is.Empty);
        return snapshot;
    }

    private async Task AssertRefusedAsync(string issue)
    {
        var issues = new List<string>();
        var snapshot = await PluginCodeSnapshot.ReadAsync(this.pluginDirectory, issues);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(issues, Does.Contain(issue));
            Assert.That(snapshot, Is.SameAs(PluginCodeSnapshot.NONE));
        }
    }

    /// <summary>
    /// Writes the tool plugin in UTF-8 without a byte order mark: its plugin.lua and its module lib/tools.lua.
    /// </summary>
    private void WritePlugin(string mainCode = MAIN_CODE)
    {
        Directory.CreateDirectory(Path.Combine(this.pluginDirectory, "lib"));
        File.WriteAllText(Path.Combine(this.pluginDirectory, "plugin.lua"), mainCode);
        File.WriteAllText(Path.Combine(this.pluginDirectory, "lib", "tools.lua"), TOOLS_CODE);
    }
}