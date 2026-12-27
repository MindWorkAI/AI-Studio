using AIStudio.Settings;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolSearch;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling.ToolSearch;

/// <summary>
/// Checks how the description of Search Tools names the available tools.
/// </summary>
[TestFixture]
public sealed class ToolSearchDescriptionTests
{
    private const string INTRODUCTION = "Load further tools. Available tools:";

    [Test]
    public void TheToolsAreGroupedByTheirCollection()
    {
        var description = ToolSearchDescription.Build(INTRODUCTION, [Entry("find_files", "files"), Entry("web_search", "web_search"), Entry("read_file", "files")]);

        Assert.That(description, Is.EqualTo($"{INTRODUCTION} files (find_files, read_file); web_search."));
    }

    [Test]
    public void EveryToolOfTheAppIsCalledByItsName()
    {
        var collections = ToolsOfTheApp.CreateCollections();
        var tools = ToolsOfTheApp.CreateTools(new SettingsManager(NullLogger<SettingsManager>.Instance, null!), null!)
            .Select(tool => new RunnableTool(tool.GetDefinition(), tool))
            .Where(tool => tool.Definition.Activation is ToolActivation.SELECTION)
            .Select(tool => ToolSearchEntry.Of(tool, collections.Where(collection => collection.GetDefinition().ToolIds.Contains(tool.Definition.Id)).Select(collection => new RegisteredCollection(collection.GetDefinition(), collection)).FirstOrDefault()))
            .ToList();

        var description = ToolSearchDescription.Build(new SearchToolsTool().GetDefinition().Function.DescriptionForLLM, tools);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(description, Has.Length.LessThanOrEqualTo(ToolSearchDescription.MAX_CHARACTERS));
            Assert.That(tools.Where(tool => !description.Contains(tool.FunctionName, StringComparison.Ordinal)).Select(tool => tool.FunctionName), Is.Empty, "A model which knows a name needs no search by words.");
        }
    }

    [Test]
    public void TheLargestCollectionsGiveWayFirst()
    {
        var tools = Enumerable.Range(1, 60).Select(number => Entry($"tool_with_a_long_name_{number}", "large_collection"))
            .Append(Entry("find_files", "files"))
            .Append(Entry("read_file", "files"))
            .ToList();

        var description = ToolSearchDescription.Build(INTRODUCTION, tools);

        Assert.That(description, Is.EqualTo($"{INTRODUCTION} large_collection (60 tools); files (find_files, read_file)."));
    }

    [Test]
    public void TheDescriptionNeverGetsTooLong()
    {
        var description = ToolSearchDescription.Build(INTRODUCTION, [..Enumerable.Range(1, 200).Select(number => Entry($"tool_of_a_plugin_{number}", $"tool_of_a_plugin_{number}"))]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(description, Has.Length.LessThanOrEqualTo(ToolSearchDescription.MAX_CHARACTERS));
            Assert.That(description, Does.StartWith($"{INTRODUCTION} tool_of_a_plugin_1; ").And.EndWith("; and more, which a search finds."));
        }
    }

    private static ToolSearchEntry Entry(string functionName, string collectionId) => new() { ToolId = functionName, FunctionName = functionName, CollectionId = collectionId };
}