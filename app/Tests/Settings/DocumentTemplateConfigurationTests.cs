using AIStudio.Settings;

using Lua;
using Lua.Standard;

using SharedTools;

using LuaTable = Lua.LuaTable;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks how a document template is read from a configuration plugin, and that what the app exports
/// can be read back.
/// </summary>
/// <remarks>
/// The file is the one value of a document template which reaches beyond the plugin: a relative path
/// has to stay inside the plugin directory, and an absolute one must not be looked up, because an
/// import reads a pasted snippet the same way, before the user agreed to anything.
/// </remarks>
[TestFixture]
public sealed class DocumentTemplateConfigurationTests
{
    private const string ID = "6b8e1a2c-3d4f-4a5b-9c6d-7e8f9a0b1c2d";

    private static readonly Guid PLUGIN_ID = new("33333333-3333-3333-3333-333333333333");

    /// <summary>
    /// The name of a template which lies next to the plugin directory, outside of it.
    /// </summary>
    private const string OUTSIDE_TEMPLATE = "Outside.dotx";

    private string testDirectory = string.Empty;
    private string pluginDirectory = string.Empty;

    [SetUp]
    public void CreatePluginDirectory()
    {
        this.testDirectory = Path.Combine(Path.GetTempPath(), $"format-template-{Guid.NewGuid():N}");
        this.pluginDirectory = Path.Combine(this.testDirectory, "plugin");
        Directory.CreateDirectory(Path.Combine(this.pluginDirectory, "templates"));
        File.WriteAllBytes(Path.Combine(this.pluginDirectory, "templates", "Report.dotx"), [1]);
        File.WriteAllBytes(Path.Combine(this.pluginDirectory, "templates", "Slides.potx"), [1]);
        File.WriteAllBytes(Path.Combine(this.pluginDirectory, "Report.pdf"), [1]);
        File.WriteAllBytes(Path.Combine(this.testDirectory, OUTSIDE_TEMPLATE), [1]);
    }

    [TearDown]
    public void DeletePluginDirectory() => Directory.Delete(this.testDirectory, true);

    [Test]
    public async Task WhatTheAppExportsIsWhatAConfigurationPluginCanReadBack()
    {
        var written = new DocumentTemplate(3, Guid.NewGuid().ToString(), "Annual \"report\"", Path.Combine(Path.GetTempPath(), "templates", "Annual report.dotx"));
        var (isValid, read) = await ParseAsync(written.ExportAsConfigurationSection(), string.Empty);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isValid, Is.True);
            Assert.That(read.Name, Is.EqualTo(written.Name));
            Assert.That(read.FilePath, Is.EqualTo(written.FilePath));
            Assert.That(read.IsEnterpriseConfiguration, Is.True);
            Assert.That(read.EnterpriseConfigurationPluginId, Is.EqualTo(PLUGIN_ID));
            Assert.That(read.Num, Is.Zero, "The number is given when the object is stored.");
        }
    }

    [TestCase("Report.dotx", Description = "A Word template, into which a document is exported.")]
    [TestCase("Slides.potx", Description = "A PowerPoint template, for the Slide Assistant.")]
    public async Task AFileOfThePluginIsFoundByItsRelativePath(string fileName)
    {
        var (isValid, read) = await ParseAsync(Snippet(ID, "Report", $"templates/{fileName}"), this.pluginDirectory);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isValid, Is.True);
            Assert.That(read.FilePath, Is.EqualTo(Path.Combine(Path.GetFullPath(this.pluginDirectory), "templates", fileName)));
        }
    }

    [Test]
    public async Task AnAbsolutePathIsNotLookedUp()
    {
        var absolutePath = Path.Combine(this.pluginDirectory, "nowhere", "Letter.dotx");
        var (isValid, read) = await ParseAsync(Snippet(ID, "Letter", absolutePath), this.pluginDirectory);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isValid, Is.True, "A network share which is not connected right now is no reason to drop the template.");
            Assert.That(read.FilePath, Is.EqualTo(absolutePath));
        }
    }

    [TestCase("../Report.dotx", Description = "A relative path must not leave the plugin directory.")]
    [TestCase("templates/Missing.dotx", Description = "A file the plugin ships has to exist.")]
    [TestCase("Report.pdf", Description = "A file which is no document template serves no export.")]
    public async Task AFileWhichCannotServeAsTemplateIsRejected(string filePath) => Assert.That((await ParseAsync(Snippet(ID, "Report", filePath), this.pluginDirectory)).IsValid, Is.False);

    [TestCase("../" + OUTSIDE_TEMPLATE)]
    [TestCase("templates/../../" + OUTSIDE_TEMPLATE)]
    [TestCase(@"templates\..\..\" + OUTSIDE_TEMPLATE)]
    public async Task APathOutOfThePluginIsRejectedAlthoughTheFileExists(string filePath)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.Exists(Path.Combine(this.testDirectory, OUTSIDE_TEMPLATE)), Is.True, "Otherwise the template would be rejected only for its missing file.");
            Assert.That((await ParseAsync(Snippet(ID, "Outside", filePath), this.pluginDirectory)).IsValid, Is.False, "A plugin must not reach a file elsewhere on the computer.");
        }
    }

    [Test]
    public async Task ALinkOutOfThePluginIsRejected()
    {
        try
        {
            File.CreateSymbolicLink(Path.Combine(this.pluginDirectory, "templates", "Linked.dotx"), Path.Combine(this.testDirectory, OUTSIDE_TEMPLATE));
            Directory.CreateSymbolicLink(Path.Combine(this.pluginDirectory, "shared"), this.testDirectory);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            // Windows lets only administrators and the developer mode create links:
            Assert.Ignore($"This system does not let the test create links: {exception.Message}");
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await ParseAsync(Snippet(ID, "Linked", "templates/Linked.dotx"), this.pluginDirectory)).IsValid, Is.False, "A link to a file outside of the plugin.");
            Assert.That((await ParseAsync(Snippet(ID, "Shared", $"shared/{OUTSIDE_TEMPLATE}"), this.pluginDirectory)).IsValid, Is.False, "A folder along the path which links out of the plugin.");
        }
    }

    [Test]
    public async Task ARelativePathInAPastedSnippetIsRejected()
    {
        // An import reads a snippet without a plugin directory, so a relative path names no file at all, also none in the working directory:
        Assert.That((await ParseAsync(Snippet(ID, "Report", "templates/Report.dotx"), string.Empty)).IsValid, Is.False);
    }

    [TestCase("no GUID", "Report", "templates/Report.dotx")]
    [TestCase(ID, "", "templates/Report.dotx")]
    [TestCase(ID, "Report", "")]
    public async Task ATemplateWithoutIdNameOrFileIsRejected(string id, string name, string filePath) => Assert.That((await ParseAsync(Snippet(id, name, filePath), this.pluginDirectory)).IsValid, Is.False);

    private static string Snippet(string id, string name, string filePath) =>
        $$"""CONFIG["DOCUMENT_TEMPLATES"][#CONFIG["DOCUMENT_TEMPLATES"]+1] = { ["Id"] = {{LuaTools.ToLuaStringLiteral(id)}}, ["Name"] = {{LuaTools.ToLuaStringLiteral(name)}}, ["FilePath"] = {{LuaTools.ToLuaStringLiteral(filePath)}} }""";

    /// <summary>
    /// Reads a document template the way a configuration plugin states it.
    /// </summary>
    /// <remarks>
    /// Through a real Lua state rather than a table put together in C#, so that the exported code
    /// has to be valid Lua before anything else is checked.
    /// </remarks>
    /// <param name="luaCode">The lines a plugin would contain, including the assignment itself.</param>
    /// <param name="pluginPath">The directory of the plugin, against which a relative path is resolved.</param>
    /// <returns>Whether the document template could be read, and the document template.</returns>
    private static async Task<(bool IsValid, DocumentTemplate DocumentTemplate)> ParseAsync(string luaCode, string pluginPath)
    {
        var state = LuaState.Create();
        state.OpenBasicLibrary();
        state.OpenTableLibrary();

        await state.DoStringAsync($$"""
                                    CONFIG = {}
                                    CONFIG["DOCUMENT_TEMPLATES"] = {}
                                    {{luaCode}}
                                    """);

        if (!state.Environment["CONFIG"].TryRead<LuaTable>(out var configTable) ||
            !configTable["DOCUMENT_TEMPLATES"].TryRead<LuaTable>(out var templatesTable) ||
            !templatesTable[1].TryRead<LuaTable>(out var templateTable))
            throw new InvalidOperationException("The code of this test did not produce a document template table.");

        var isValid = DocumentTemplate.TryParseDocumentTemplateTable(1, templateTable, PLUGIN_ID, pluginPath, out var parsed);
        return (isValid, (DocumentTemplate)parsed);
    }
}