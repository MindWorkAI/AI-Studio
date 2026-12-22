using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.WebSearch;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.WebSearch.SearXNG;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks that the default which the settings dialog names for a choice is the value the tool reads while nothing is
/// chosen.
/// </summary>
/// <remarks>
/// ToolSystemInvarianceTests checks that every optional choice of the app names a default among its options. These
/// tests check that it is the right one, against the methods the tools read their settings with.
/// </remarks>
[TestFixture]
public sealed class ToolChoiceDefaultTests
{
    [Test]
    public void FindFilesNamesTheDefaultsItReads()
    {
        var tool = new FindFilesTool(null!, null!, NullLogger<FindFilesTool>.Instance);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(DefaultOf(tool, "searchScope"), Is.EqualTo(FilesToolSettings.ReadSearchScope(null).ToString()));
            Assert.That(DefaultOf(tool, "outboundDataRestriction"), Is.EqualTo(FilesToolSettings.ReadOutboundDataRestriction(null).ToString()));
            Assert.That(DefaultOf(tool, "imageReading"), Is.EqualTo(FilesToolSettings.ReadImageReading(null).ToString()));
        }
    }

    [Test]
    public void ReadWebPageNamesTheDefaultsItReads()
    {
        var tool = new ReadWebPageTool(null!, null!, null!, NullLogger<ReadWebPageTool>.Instance);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(DefaultOf(tool, "freeAddressChoice"), Is.EqualTo(ReadWebPageTool.ReadFreeAddressChoice(null).ToString()));
            Assert.That(DefaultOf(tool, "internalPageOutboundDataRestriction"), Is.EqualTo(ReadWebPageTool.ReadInternalPageOutboundDataRestriction(null).ToString()));
            Assert.That(DefaultOf(tool, "documentAccess"), Is.EqualTo(ReadWebPageTool.ReadDocumentAccess(null).ToString()));
            Assert.That(DefaultOf(tool, "attachDocuments"), Is.EqualTo(ReadWebPageTool.ReadAttachedDocuments(null).ToString()));
        }
    }

    [Test]
    public void WebSearchNamesTheDefaultItReads()
    {
        var tool = new WebSearchTool([new SearXNGSearchBackend()], null!, null!, NullLogger<WebSearchTool>.Instance);

        Assert.That(DefaultOf(tool, "backendStrategy"), Is.EqualTo(WebSearchTool.ReadBackendStrategy(new Dictionary<string, string>()).ToString()));
    }

    private static string? DefaultOf(IToolImplementation tool, string fieldName) => tool.GetSettingsFieldDefaultValue(fieldName, tool.GetDefinition().SettingsSchema.Properties[fieldName]);
}