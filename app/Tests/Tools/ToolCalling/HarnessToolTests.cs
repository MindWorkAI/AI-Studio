using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks that a tool which only a harness offers stays out of everything people select, list, or switch off.
/// </summary>
/// <remarks>
/// Such a tool serves the conversation itself, see ToolActivation.HARNESS. A selection which names it, e.g., one an
/// organization wrote by hand, must neither show nor run it, while the registry still knows it for the harness.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class HarnessToolTests : ToolRegistryTestBase
{
    private const string HARNESS_TOOL_ID = "harness_tool";
    private const string COLLECTION_ID = "test_collection";

    [Test]
    public async Task AHarnessToolAppearsInNoList()
    {
        var registry = this.CreateRegistryWithHarnessTool();

        var forTheChat = await registry.GetCatalogAsync(AIStudio.Tools.Components.CHAT);
        var forTheSettings = await registry.GetCatalogAsync(registry.GetAllDefinitions());
        var selectable = await registry.FilterSelectableToolIdsAsync(AIStudio.Tools.Components.CHAT, [TOOL_ID, HARNESS_TOOL_ID]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(forTheChat.Select(item => item.Id), Is.EqualTo(new[] { TOOL_ID }), "The selection below the message field.");
            Assert.That(forTheSettings.Select(item => item.Id), Is.EqualTo(new[] { TOOL_ID }), "The tool list of the app settings.");
            Assert.That(registry.GetDefinitionsForComponent(AIStudio.Tools.Components.CHAT).Select(definition => definition.Id), Is.EqualTo(new[] { TOOL_ID }));
            Assert.That(selectable, Is.EquivalentTo(new[] { TOOL_ID }));
        }
    }

    [Test]
    public async Task ASelectionNeitherKeepsNorRunsAHarnessTool()
    {
        var registry = this.CreateRegistryWithHarnessTool();
        string[] selection = [TOOL_ID, HARNESS_TOOL_ID];

        var runnableTools = await registry.GetRunnableToolsAsync(this.ContextFor(ToolCapableProvider()), selection, mayRunTools: true);
        var counted = registry.FilterToolIdsForProvider(ToolCapableProvider(), selection, OutboundDataRestriction.UNRESTRICTED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.NormalizeSelection(selection), Is.EquivalentTo(new[] { TOOL_ID }), "Nobody selects the tool, so no selection keeps it.");
            Assert.That(runnableTools.Select(tool => tool.Definition.Id), Is.EqualTo(new[] { TOOL_ID }), "Only the harness which needs the tool offers it.");
            Assert.That(counted, Is.EquivalentTo(new[] { TOOL_ID }), "The token count follows the request.");
        }
    }

    [Test]
    public void AHarnessToolJoinsNoCollection()
    {
        var registry = this.CreateRegistry([new TestCollection(COLLECTION_ID, ConfidenceLevel.NONE, TOOL_ID, HARNESS_TOOL_ID)], new TestTool(Definition()), new TestTool(Definition(HARNESS_TOOL_ID, activation: ToolActivation.HARNESS)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.GetCollectionId(TOOL_ID), Is.EqualTo(COLLECTION_ID));
            Assert.That(registry.GetCollectionId(HARNESS_TOOL_ID), Is.EqualTo(HARNESS_TOOL_ID), "Selecting the collection would otherwise select the tool as well.");
        }
    }

    [Test]
    public void TheRegistryStillKnowsAHarnessTool()
    {
        var registry = this.CreateRegistryWithHarnessTool();

        Assert.That(registry.GetDefinition(HARNESS_TOOL_ID)?.Activation, Is.EqualTo(ToolActivation.HARNESS), "The harness finds the tool by its ID.");
    }

    private ToolRegistry CreateRegistryWithHarnessTool() => this.CreateRegistry(new TestTool(Definition()), new TestTool(Definition(HARNESS_TOOL_ID, activation: ToolActivation.HARNESS)));
}