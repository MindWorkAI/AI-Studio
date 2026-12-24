using System.Security.Cryptography;
using System.Text;

using SharedTools;

namespace AIStudio.Tests.Tools.ToolPlugins;

/// <summary>
/// Checks the hash by which organizations approve a tool plugin, and users consent to one.
/// </summary>
/// <remarks>
/// The hash takes every file of the plugin into account, in a fixed format: whatever changes in the
/// plugin directory has to change the hash, and the same files have to give the same hash on every
/// computer. Both AI Studio and the build command tool-plugin-hash compute it with ToolPluginHash.
/// </remarks>
[TestFixture]
public sealed class ToolPluginHashTests
{
    private static readonly Dictionary<string, string> FILES = new()
    {
        ["plugin.lua"] = "require(\"lib/größe\")",
        ["lib/größe.lua"] = "return 42",
        ["README.md"] = "# ä ß € é ø ş ł ж 日本 한",
        ["daten/日本 한 ж.txt"] = "ä ß € é ø ş ł",
    };

    private string testDirectory = string.Empty;

    [SetUp]
    public void CreateTestDirectory()
    {
        this.testDirectory = Path.Combine(Path.GetTempPath(), $"ai-studio-tool-plugin-hash-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.testDirectory);
    }

    [TearDown]
    public void RemoveTestDirectory()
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
    public async Task TheHashFollowsItsFormat()
    {
        var directory = this.WritePlugin("plugin", FILES);

        var result = await ToolPluginHash.ComputeAsync(directory);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Hash, Is.EqualTo(HashByTheFormat(FILES)));
            Assert.That(result.FileHashes.Keys, Is.EqualTo(FILES.Keys.Order(StringComparer.Ordinal)), "The files are taken in the ordinal order of their paths, with forward slashes.");
            Assert.That(result.FileHashes["README.md"], Is.EqualTo(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(FILES["README.md"])))));
        }
    }

    [Test]
    public async Task TheOrderInWhichTheFilesWereWrittenDoesNotCount()
    {
        var first = this.WritePlugin("first", FILES);
        var second = this.WritePlugin("second", FILES.Reverse().ToDictionary());

        Assert.That((await ToolPluginHash.ComputeAsync(first)).Hash, Is.EqualTo((await ToolPluginHash.ComputeAsync(second)).Hash));
    }

    [TestCase("a file which is no Lua changes")]
    [TestCase("a Lua file changes")]
    [TestCase("a file is renamed")]
    [TestCase("a file moves into a folder")]
    [TestCase("a file is added")]
    [TestCase("a file is removed")]
    [TestCase("a file is emptied")]
    public async Task EveryChangeChangesTheHash(string change)
    {
        var directory = this.WritePlugin("plugin", FILES);
        var before = await ToolPluginHash.ComputeAsync(directory);

        switch (change)
        {
            case "a file which is no Lua changes":
                File.WriteAllText(Path.Combine(directory, "README.md"), "# Changed");
                break;

            case "a Lua file changes":
                File.WriteAllText(Path.Combine(directory, "lib", "größe.lua"), "return 43");
                break;

            case "a file is renamed":
                File.Move(Path.Combine(directory, "README.md"), Path.Combine(directory, "README.txt"));
                break;

            case "a file moves into a folder":
                File.Move(Path.Combine(directory, "README.md"), Path.Combine(directory, "lib", "README.md"));
                break;

            case "a file is added":
                File.WriteAllText(Path.Combine(directory, "NOTES.md"), "Notes");
                break;

            case "a file is removed":
                File.Delete(Path.Combine(directory, "README.md"));
                break;

            case "a file is emptied":
                File.WriteAllText(Path.Combine(directory, "README.md"), string.Empty);
                break;
        }

        Assert.That((await ToolPluginHash.ComputeAsync(directory)).Hash, Is.Not.EqualTo(before.Hash));
    }

    [Test]
    public async Task AnEmptyFolderDoesNotCount()
    {
        var directory = this.WritePlugin("plugin", FILES);
        var before = await ToolPluginHash.ComputeAsync(directory);

        Directory.CreateDirectory(Path.Combine(directory, "empty"));

        Assert.That((await ToolPluginHash.ComputeAsync(directory)).Hash, Is.EqualTo(before.Hash));
    }

    [Test]
    public async Task FilesWhichFileManagersLeaveDoNotCount()
    {
        var directory = this.WritePlugin("plugin", FILES);
        var before = await ToolPluginHash.ComputeAsync(directory);

        File.WriteAllText(Path.Combine(directory, ".DS_Store"), "Finder");
        File.WriteAllText(Path.Combine(directory, "._plugin.lua"), "AppleDouble");
        File.WriteAllText(Path.Combine(directory, "lib", "Thumbs.db"), "Explorer");
        File.WriteAllText(Path.Combine(directory, "desktop.ini"), "Explorer");

        Assert.That((await ToolPluginHash.ComputeAsync(directory)).Hash, Is.EqualTo(before.Hash));
    }

    [Test]
    public async Task ANameCountsInNormalizationFormC()
    {
        var composed = this.WritePlugin("composed", new Dictionary<string, string> { ["\u00E4.lua"] = "return 1" });
        var decomposed = this.WritePlugin("decomposed", new Dictionary<string, string> { ["a\u0308.lua"] = "return 1" });

        var result = await ToolPluginHash.ComputeAsync(decomposed);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Hash, Is.EqualTo((await ToolPluginHash.ComputeAsync(composed)).Hash), "macOS may write a name decomposed, and the hash has to match the one computed elsewhere.");
            Assert.That(result.FileHashes.Keys, Is.EqualTo(new[] { "\u00E4.lua" }));
        }
    }

    [Test]
    public void TwoNamesWhichDifferOnlyInTheirNormalizationAreRefused()
    {
        var directory = this.WritePlugin("plugin", new Dictionary<string, string> { ["\u00E4.lua"] = "return 1", ["a\u0308.lua"] = "return 2" });
        if (Directory.GetFiles(directory).Length < 2)
            Assert.Ignore("This file system takes both names for the same file.");

        var exception = Assert.Throws<ToolPluginFileException>(() => ToolPluginHash.ListFiles(directory));

        Assert.That(exception?.Problem, Is.EqualTo(ToolPluginFileProblem.SAME_NAME));
    }

    [Test]
    public void ALinkToAFileIsRefused()
    {
        var directory = this.WritePlugin("plugin", FILES);
        var outside = this.WritePlugin("outside", new Dictionary<string, string> { ["secret.lua"] = "return 42" });
        CreateLinkOrIgnore(() => File.CreateSymbolicLink(Path.Combine(directory, "lib", "secret.lua"), Path.Combine(outside, "secret.lua")));

        var exception = Assert.Throws<ToolPluginFileException>(() => ToolPluginHash.ListFiles(directory));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception?.Problem, Is.EqualTo(ToolPluginFileProblem.LINK));
            Assert.That(exception?.RelativePath, Is.EqualTo("lib/secret.lua"));
        }
    }

    [Test]
    public void ALinkToAFolderIsRefused()
    {
        var directory = this.WritePlugin("plugin", FILES);
        var outside = this.WritePlugin("outside", new Dictionary<string, string> { ["secret.lua"] = "return 42" });
        CreateLinkOrIgnore(() => Directory.CreateSymbolicLink(Path.Combine(directory, "other"), outside));

        var exception = Assert.Throws<ToolPluginFileException>(() => ToolPluginHash.ListFiles(directory));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception?.Problem, Is.EqualTo(ToolPluginFileProblem.LINK));
            Assert.That(exception?.RelativePath, Is.EqualTo("other"));
        }
    }

    [Test]
    public async Task ThePluginDirectoryItselfMayBeALink()
    {
        var directory = this.WritePlugin("plugin", FILES);
        var link = Path.Combine(this.testDirectory, "link");
        CreateLinkOrIgnore(() => Directory.CreateSymbolicLink(link, directory));

        Assert.That((await ToolPluginHash.ComputeAsync(link)).Hash, Is.EqualTo((await ToolPluginHash.ComputeAsync(directory)).Hash));
    }

    [TestCase(3)]
    [TestCase(5)]
    public async Task AFileWhoseLengthChangedIsRefused(long listedLength)
    {
        using var writer = new ToolPluginHashWriter();
        using var content = new MemoryStream([1, 2, 3, 4]);

        var exception = await Assert.ThrowsAsync<ToolPluginFileException>(async () => await writer.AddAsync("data.bin", content, listedLength));

        Assert.That(exception?.Problem, Is.EqualTo(ToolPluginFileProblem.CHANGED_WHILE_READING));
    }

    [Test]
    public void TheFilesHaveToBeAddedInTheirOrder()
    {
        using var writer = new ToolPluginHashWriter();
        writer.Add("plugin.lua", []);

        Assert.Throws<InvalidOperationException>(() => writer.Add("lib/helpers.lua", []));
    }

    /// <summary>
    /// Computes the hash by its documented format, independently of ToolPluginHashWriter.
    /// </summary>
    private static string HashByTheFormat(IReadOnlyDictionary<string, string> files)
    {
        using var bytes = new MemoryStream();
        using (var writer = new BinaryWriter(bytes, Encoding.UTF8, leaveOpen: true))
        {
            foreach (var (path, content) in files.OrderBy(file => file.Key, StringComparer.Ordinal))
            {
                var pathBytes = Encoding.UTF8.GetBytes(path);
                var contentBytes = Encoding.UTF8.GetBytes(content);
                writer.Write(pathBytes.Length);
                writer.Write(pathBytes);
                writer.Write((long)contentBytes.Length);
                writer.Write(contentBytes);
            }
        }

        return Convert.ToHexString(SHA256.HashData(bytes.ToArray()));
    }

    private static void CreateLinkOrIgnore(Action createLink)
    {
        try
        {
            createLink();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Assert.Ignore($"Creating symbolic links needs a privilege this system does not grant: {e.Message}");
        }
    }

    /// <summary>
    /// Writes the files of a plugin into a directory of its own, in UTF-8 without a byte order mark.
    /// </summary>
    /// <returns>The plugin directory.</returns>
    private string WritePlugin(string name, IReadOnlyDictionary<string, string> files)
    {
        var directory = Path.Combine(this.testDirectory, name);
        Directory.CreateDirectory(directory);
        foreach (var (relativePath, content) in files)
        {
            var path = Path.Combine(directory, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }

        return directory;
    }
}