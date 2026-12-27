using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks what the model may call in an answer, and what it knows of it at each point.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class ToolOfferTests : ToolRegistryTestBase
{
    private const string SEARCH_TOOL_ID = "search_test_tools";
    private const string DIRECT_TOOL_ID = "direct_tool";
    private const string FIRST_TOOL_ID = "first_tool";
    private const string SECOND_TOOL_ID = "second_tool";

    [Test]
    public void ADirectOfferHandsOverEveryToolRightAway()
    {
        var offer = OfferOf(new TestTool(Definition(FIRST_TOOL_ID)), new TestTool(Definition(SECOND_TOOL_ID)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offer.SearchTool, Is.Null);
            Assert.That(offer.DeferredTools, Is.Empty);
            Assert.That(Ids(offer.Tools), Is.EqualTo(new[] { FIRST_TOOL_ID, SECOND_TOOL_ID }));
            Assert.That(Ids(offer.ToolsAtStart), Is.EqualTo(new[] { FIRST_TOOL_ID, SECOND_TOOL_ID }));
            Assert.That(Ids(offer.ToolsInContext), Is.EqualTo(new[] { FIRST_TOOL_ID, SECOND_TOOL_ID }));
        }
    }

    [Test]
    public void AnOfferWithASearchKeepsTheOtherToolsBack()
    {
        var offer = OfferWithSearch();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Ids(offer.ToolsAtStart), Is.EqualTo(new[] { SEARCH_TOOL_ID, DIRECT_TOOL_ID }), "The search comes first.");
            Assert.That(Ids(offer.Tools), Is.EqualTo(new[] { DIRECT_TOOL_ID, FIRST_TOOL_ID, SECOND_TOOL_ID }), "The model may call the deferred tools as well, once it found them. The search is no tool of the user.");
            Assert.That(offer.Find(FIRST_TOOL_ID)?.Definition.Id, Is.EqualTo(FIRST_TOOL_ID));
            Assert.That(offer.Find(SEARCH_TOOL_ID)?.Definition.Id, Is.EqualTo(SEARCH_TOOL_ID));
            Assert.That(offer.Find("unknown_tool"), Is.Null);
            Assert.That(offer.IsInContext(FIRST_TOOL_ID), Is.False);
            Assert.That(offer.IsInContext(DIRECT_TOOL_ID), Is.True);
        }
    }

    [Test]
    public void ALoadedToolJoinsAtTheEnd()
    {
        var offer = OfferWithSearch();
        var atStart = offer.ToolsInContext;

        var loaded = offer.Load([SECOND_TOOL_ID]);
        var loadedLater = offer.Load([FIRST_TOOL_ID, SECOND_TOOL_ID]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Ids(loaded), Is.EqualTo(new[] { SECOND_TOOL_ID }));
            Assert.That(Ids(loadedLater), Is.EqualTo(new[] { FIRST_TOOL_ID }), "The model knows the other one already.");
            Assert.That(Ids(offer.ToolsInContext), Is.EqualTo(new[] { SEARCH_TOOL_ID, DIRECT_TOOL_ID, SECOND_TOOL_ID, FIRST_TOOL_ID }), "In the order of loading, so that nothing the model read before changes.");
            Assert.That(Ids(offer.DeferredTools), Is.EqualTo(new[] { FIRST_TOOL_ID, SECOND_TOOL_ID }), "What went out with the first request stays the same.");
            Assert.That(atStart, Has.Count.EqualTo(2), "Whoever holds the list keeps what they saw.");
        }
    }

    [Test]
    public void OnlyADeferredToolCanBeLoaded()
    {
        var offer = OfferWithSearch();

        var loaded = offer.Load([DIRECT_TOOL_ID, "unknown_tool", SEARCH_TOOL_ID, FIRST_TOOL_ID, FIRST_TOOL_ID]);

        Assert.That(Ids(loaded), Is.EqualTo(new[] { FIRST_TOOL_ID }));
    }

    private static ToolOffer OfferWithSearch() => ToolOffer.WithSearch(Tool(SEARCH_TOOL_ID), [Tool(DIRECT_TOOL_ID)], [Tool(FIRST_TOOL_ID), Tool(SECOND_TOOL_ID)], []);

    private static RunnableTool Tool(string toolId)
    {
        var tool = new TestTool(Definition(toolId));
        return new RunnableTool(tool.GetDefinition(), tool);
    }

    private static List<string> Ids(IEnumerable<RunnableTool> tools) => tools.Select(tool => tool.Definition.Id).ToList();
}