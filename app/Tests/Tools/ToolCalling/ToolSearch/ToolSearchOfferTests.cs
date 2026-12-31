using AIStudio.Provider;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolSearch;

namespace AIStudio.Tests.Tools.ToolCalling.ToolSearch;

/// <summary>
/// Checks when a request offers a search instead of all of its tools, and what it offers then.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class ToolSearchOfferTests : ToolRegistryTestBase
{
    private const string FIRST = "first_tool";
    private const string SECOND = "second_tool";
    private const string THIRD = "third_tool";
    private const string OFFERS_ITSELF = "tool_from_the_chat";
    private const string COLLECTION = "test_collection";
    private const string INSTRUCTIONS = "Call this tool with care.";
    private const string RULE = "Never do this on your own.";

    /// <summary>
    /// The threshold of the provider below, in characters.
    /// </summary>
    private const int THRESHOLD = 8_000;

    private static readonly string[] ALL = [FIRST, SECOND, THIRD];

    [TestCase(0, false)]
    [TestCase(4, true)]
    public async Task TheSearchComesOnceTheToolsTakeMoreThanTheThreshold(int additionalCharacters, bool isSearchExpected)
    {
        var registry = this.CreateRegistryWithSearch([], Tool(FIRST, THRESHOLD / 2, INSTRUCTIONS), Tool(SECOND, THRESHOLD / 2 + additionalCharacters));

        var offer = await registry.GetOfferAsync(this.ContextFor(Provider()), [FIRST, SECOND], mayRunTools: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offer.SearchTool is not null, Is.EqualTo(isSearchExpected));
            Assert.That(Ids(offer.Tools), Is.EqualTo(new[] { FIRST, SECOND }), "The model reaches both either way.");
            Assert.That(Ids(offer.ToolsAtStart), Is.EqualTo(isSearchExpected ? [ToolSelectionRules.SEARCH_TOOLS_TOOL_ID] : new[] { FIRST, SECOND }));
        }
    }

    [Test]
    public async Task OnlyTheSelectedToolsCount()
    {
        var registry = this.CreateRegistryWithSearch([], Tool(FIRST, THRESHOLD / 2), Tool(SECOND, THRESHOLD), Tool(OFFERS_ITSELF, THRESHOLD, activation: ToolActivation.CONTEXT));

        var offer = await registry.GetOfferAsync(this.ContextFor(Provider()), [FIRST], mayRunTools: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offer.SearchTool, Is.Null);
            Assert.That(Ids(offer.ToolsAtStart), Is.EquivalentTo(new[] { FIRST, OFFERS_ITSELF }));
        }
    }

    [TestCase(0, false)]
    [TestCase(4, true)]
    public async Task TheInstructionsOfACollectionCountOnce(int additionalCharacters, bool isSearchExpected)
    {
        var collection = new TestCollection(COLLECTION, ConfidenceLevel.NONE, FIRST, SECOND) { SystemPromptInstructions = new string('x', THRESHOLD / 2) };
        var registry = this.CreateRegistryWithSearch([collection], Tool(FIRST, THRESHOLD / 4), Tool(SECOND, THRESHOLD / 4 + additionalCharacters));

        var offer = await registry.GetOfferAsync(this.ContextFor(Provider()), [COLLECTION], mayRunTools: true);

        Assert.That(offer.SearchTool is not null, Is.EqualTo(isSearchExpected));
    }

    [Test]
    public async Task ALargerContextWindowHoldsTheSameTools()
    {
        var registry = this.CreateRegistryWithSearch([], Tool(FIRST, THRESHOLD + 4));

        var inSmallWindow = await registry.GetOfferAsync(this.ContextFor(Provider()), [FIRST], mayRunTools: true);
        var inLargeWindow = await registry.GetOfferAsync(this.ContextFor(Provider(contextWindow: 40_000)), [FIRST], mayRunTools: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(inSmallWindow.SearchTool, Is.Not.Null);
            Assert.That(inLargeWindow.SearchTool, Is.Null, "Each message decides anew, e.g., after the user chose another model.");
        }
    }

    [Test]
    public async Task WithoutTheSettingEveryRequestBringsAllToolsAlong()
    {
        this.SettingsManager.ConfigurationData.Tools.UseToolSearch = false;
        var registry = this.CreateRegistryWithSearch([], Tool(FIRST, THRESHOLD), Tool(SECOND, THRESHOLD));
        var context = this.ContextFor(Provider());
        context.ChatThread.RememberLoadedTools([SECOND]);

        var offer = await registry.GetOfferAsync(context, [FIRST, SECOND], mayRunTools: true);
        var estimate = registry.EstimateToolsAtStart(context.Provider, [FIRST, SECOND], [], context.ChatThread);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offer.SearchTool, Is.Null);
            Assert.That(Ids(offer.ToolsAtStart), Is.EqualTo(new[] { FIRST, SECOND }));
            Assert.That(estimate.Select(definition => definition.Id), Is.EqualTo(new[] { FIRST, SECOND }));
        }
    }

    [Test]
    public async Task ARegistryWithoutTheSearchOffersEveryTool()
    {
        var registry = this.CreateRegistry(Tool(FIRST, THRESHOLD * 2));

        var offer = await registry.GetOfferAsync(this.ContextFor(Provider()), [FIRST], mayRunTools: true);

        Assert.That(Ids(offer.ToolsAtStart), Is.EqualTo(new[] { FIRST }));
    }

    [Test]
    public async Task TheLoadedToolsFollowInTheOrderOfLoading()
    {
        var registry = this.CreateRegistryWithSearch([], Tool(FIRST, THRESHOLD), Tool(SECOND, THRESHOLD), Tool(THIRD, THRESHOLD), Tool(OFFERS_ITSELF, 400, activation: ToolActivation.CONTEXT));
        var context = this.ContextFor(Provider());
        var before = await registry.GetOfferAsync(context, ALL, mayRunTools: true);

        // The second one belongs to a tool the user deselected meanwhile, or to a plugin which is gone:
        context.ChatThread.RememberLoadedTools([THIRD, "a_tool_of_the_past", FIRST]);
        var after = await registry.GetOfferAsync(context, ALL, mayRunTools: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Ids(before.ToolsAtStart), Is.EqualTo(new[] { ToolSelectionRules.SEARCH_TOOLS_TOOL_ID, OFFERS_ITSELF }), "A tool which offers itself is there right away.");
            Assert.That(Ids(before.DeferredTools), Is.EqualTo(ALL));
            Assert.That(Ids(after.ToolsAtStart), Is.EqualTo(new[] { ToolSelectionRules.SEARCH_TOOLS_TOOL_ID, OFFERS_ITSELF, THIRD, FIRST }));
            Assert.That(Ids(after.DeferredTools), Is.EqualTo(new[] { SECOND }));
            Assert.That(after.SearchTool!.Definition.Function.DescriptionForLLM, Is.EqualTo(before.SearchTool!.Definition.Function.DescriptionForLLM), "A description which changes with each loaded tool would break the prompt cache of the provider.");
            Assert.That(after.SearchTool!.Definition.Function.DescriptionForLLM, Does.Not.Contain(OFFERS_ITSELF));
        }
    }

    [Test]
    public async Task NothingIsLeftToSearchOnceEveryToolIsLoaded()
    {
        var registry = this.CreateRegistryWithSearch([], Tool(FIRST, THRESHOLD), Tool(SECOND, THRESHOLD));
        var context = this.ContextFor(Provider());
        context.ChatThread.RememberLoadedTools([SECOND, FIRST]);

        var offer = await registry.GetOfferAsync(context, [FIRST, SECOND], mayRunTools: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offer.SearchTool, Is.Null);
            Assert.That(offer.DeferredTools, Is.Empty);
        }
    }

    [Test]
    public async Task NothingIsLeftToSearchWhenTheOtherToolsOfferNothing()
    {
        // For example, a tool for mailboxes in a chat whose provider none of them accepts:
        var withoutFunction = new TestTool(Definition(SECOND), resolve: _ => null);
        var registry = this.CreateRegistryWithSearch([], Tool(FIRST, THRESHOLD * 2), withoutFunction);
        var context = this.ContextFor(Provider());
        context.ChatThread.RememberLoadedTools([FIRST]);

        var offer = await registry.GetOfferAsync(context, [FIRST, SECOND], mayRunTools: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offer.SearchTool, Is.Null);
            Assert.That(Ids(offer.ToolsAtStart), Is.EqualTo(new[] { FIRST }));
        }
    }

    [Test]
    public async Task TheSearchKnowsNoToolWhichMayNotRun()
    {
        //
        // The user did not select the second tool, and the third one is not available. Neither its name nor a search may
        // bring it back:
        //
        var unavailable = Tool(THIRD, THRESHOLD);
        unavailable.IsAvailable = false;
        var registry = this.CreateRegistryWithSearch([], Tool(FIRST, THRESHOLD * 2), Tool(SECOND, THRESHOLD), unavailable);

        var offer = await registry.GetOfferAsync(this.ContextFor(Provider()), [FIRST, THIRD], mayRunTools: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offer.SearchableTools.Select(entry => entry.ToolId), Is.EqualTo(new[] { FIRST }));
            Assert.That(offer.SearchTool!.Definition.Function.DescriptionForLLM, Does.Contain(FIRST).And.Not.Contain(SECOND).And.Not.Contain(THIRD));
            Assert.That(offer.Load([SECOND, THIRD]), Is.Empty);
        }
    }

    [Test]
    public async Task AToolWhichServesAnotherOneWaitsForIt()
    {
        const string CREATE_DOCUMENT = ToolSelectionRules.CREATE_DOCUMENT_TOOL_ID;
        const string DESCRIBE_TEMPLATE = ToolSelectionRules.DESCRIBE_DOCUMENT_TEMPLATE_TOOL_ID;
        var registry = this.CreateRegistryWithSearch([], Tool(CREATE_DOCUMENT, THRESHOLD), Tool(FIRST, THRESHOLD), Tool(DESCRIBE_TEMPLATE, 400, activation: ToolActivation.CONTEXT));
        var context = this.ContextFor(Provider());

        var before = await registry.GetOfferAsync(context, [CREATE_DOCUMENT, FIRST], mayRunTools: true);
        context.ChatThread.RememberLoadedTools([CREATE_DOCUMENT]);
        var after = await registry.GetOfferAsync(context, [CREATE_DOCUMENT, FIRST], mayRunTools: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Ids(before.ToolsAtStart), Is.EqualTo(new[] { ToolSelectionRules.SEARCH_TOOLS_TOOL_ID }));
            Assert.That(before.SearchableTools.Select(entry => entry.ToolId), Does.Not.Contain(DESCRIBE_TEMPLATE), "It is of no use alone.");
            Assert.That(Ids(after.ToolsAtStart), Is.EqualTo(new[] { ToolSelectionRules.SEARCH_TOOLS_TOOL_ID, CREATE_DOCUMENT, DESCRIBE_TEMPLATE }), "Also when it appeared only after Create Document was loaded.");
        }
    }

    [Test]
    public async Task TheToolsForStoredResultsWaitUntilThereIsAResult()
    {
        const string LINEAR_ALGEBRA = ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID;
        const string READ_RESULT = ToolSelectionRules.READ_RESULT_TOOL_ID;
        const string SHOW_RESULT = ToolSelectionRules.SHOW_RESULT_TOOL_ID;
        const string SEARCH = ToolSelectionRules.SEARCH_TOOLS_TOOL_ID;
        string[] selected = [LINEAR_ALGEBRA, FIRST];
        var registry = this.CreateRegistryWithSearch([], Tool(LINEAR_ALGEBRA, THRESHOLD), Tool(FIRST, THRESHOLD), Tool(READ_RESULT, 400, activation: ToolActivation.CONTEXT), Tool(SHOW_RESULT, 400, activation: ToolActivation.CONTEXT));
        var context = this.ContextFor(Provider());

        var before = await registry.GetOfferAsync(context, selected, mayRunTools: true);
        var estimateBefore = Estimate();
        context.ChatThread.KeptCalculationResults.Add(new() { Id = "r1" });
        var withResult = await registry.GetOfferAsync(context, selected, mayRunTools: true);
        var estimateWithResult = Estimate();
        context.ChatThread.RememberLoadedTools([LINEAR_ALGEBRA]);
        var loaded = await registry.GetOfferAsync(context, selected, mayRunTools: true);
        var estimateLoaded = Estimate();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Ids(before.ToolsAtStart), Is.EqualTo(new[] { SEARCH }));
            Assert.That(Ids(withResult.ToolsAtStart), Is.EqualTo(new[] { SEARCH, READ_RESULT, SHOW_RESULT }), "The model knows the ID from an earlier answer, but could not find the tools.");
            Assert.That(Ids(loaded.ToolsAtStart), Is.EqualTo(new[] { SEARCH, LINEAR_ALGEBRA, READ_RESULT, SHOW_RESULT }), "Only once, and in the place where it was loaded.");
            Assert.That(estimateBefore, Is.EquivalentTo(Ids(before.ToolsAtStart)));
            Assert.That(estimateWithResult, Is.EquivalentTo(Ids(withResult.ToolsAtStart)));
            Assert.That(estimateLoaded, Is.EquivalentTo(Ids(loaded.ToolsAtStart)));
        }

        return;

        string[] Estimate() => [..registry.EstimateToolsAtStart(context.Provider, selected, ToolSelectionRules.TOOLS_USING_STORED_RESULTS, context.ChatThread).Select(definition => definition.Id)];
    }

    [Test]
    public async Task TheToolsLearnWhetherTheModelSearchesThem()
    {
        var tool = Tool(FIRST, THRESHOLD, INSTRUCTIONS);
        var registry = this.CreateRegistryWithSearch([], tool, Tool(SECOND, THRESHOLD));

        await registry.GetOfferAsync(this.ContextFor(Provider()), [FIRST], mayRunTools: true);
        var alone = tool.LastInstructionsContext?.SearchesTools;
        await registry.GetOfferAsync(this.ContextFor(Provider()), [FIRST, SECOND], mayRunTools: true);
        var withAnother = tool.LastInstructionsContext?.SearchesTools;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(alone, Is.False);
            Assert.That(withAnother, Is.True);
        }
    }

    [Test]
    public async Task TheModelReadsTheRuleOfAToolItDidNotLoadYet()
    {
        var registry = this.CreateRegistryWithSearch([], ToolWithRule(FIRST), Tool(SECOND, THRESHOLD, INSTRUCTIONS));
        var context = this.ContextFor(Provider());

        var before = Definitions(await registry.GetOfferAsync(context, [FIRST, SECOND], mayRunTools: true));
        var estimate = registry.EstimateToolsAtStart(context.Provider, [FIRST, SECOND], [], context.ChatThread);
        context.ChatThread.RememberLoadedTools([FIRST]);
        var after = Definitions(await registry.GetOfferAsync(context, [FIRST, SECOND], mayRunTools: true));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ToolSelectionRules.BuildToolPolicyPrompt(before), Does.EndWith($"## Tool `{FIRST}`\n{RULE} This tool is not loaded yet: load it first."), "Only the rule, and nothing about a tool without one.");
            Assert.That(ToolSelectionRules.GetInstructedTools(before).Select(definition => definition.Id), Is.EqualTo(new[] { FIRST }), "The dialog with the system prompt names the tool, and not the search.");
            Assert.That(before.Select(definition => definition.Id), Is.EqualTo(new[] { ToolSelectionRules.SEARCH_TOOLS_TOOL_ID }), "The rule alone does not load the tool.");
            Assert.That(ToolSelectionRules.BuildToolPolicyPrompt(estimate), Is.EqualTo(ToolSelectionRules.BuildToolPolicyPrompt(before)), "The token count holds the rule as well.");
            Assert.That(ToolSelectionRules.BuildToolPolicyPrompt(after), Does.EndWith($"## Tool `{FIRST}`\n{RULE} {INSTRUCTIONS}"), "Once loaded, the tool brings its instructions along, which hold the rule.");
        }
    }

    [Test]
    public async Task WithoutTheSearchARuleStandsOnlyInTheInstructions()
    {
        var registry = this.CreateRegistryWithSearch([], ToolWithRule(FIRST));

        var offered = Definitions(await registry.GetOfferAsync(this.ContextFor(Provider()), [FIRST], mayRunTools: true));

        Assert.That(ToolSelectionRules.BuildToolPolicyPrompt(offered), Does.EndWith($"## Tool `{FIRST}`\n{RULE} {INSTRUCTIONS}").And.Not.Contain("not loaded yet"));
    }

    [TestCase(10_000)]
    [TestCase(100_000)]
    public async Task TheTokenCountExpectsWhatTheRequestBringsAlong(int contextWindow)
    {
        var registry = this.CreateRegistryWithSearch([new TestCollection(COLLECTION, ConfidenceLevel.NONE, FIRST, SECOND)], Tool(FIRST, THRESHOLD, INSTRUCTIONS), Tool(SECOND, THRESHOLD), Tool(THIRD, THRESHOLD), Tool(OFFERS_ITSELF, 400, activation: ToolActivation.CONTEXT));
        var context = this.ContextFor(Provider(contextWindow));
        context.ChatThread.RememberLoadedTools([SECOND, "a_tool_of_the_past"]);

        var offer = await registry.GetOfferAsync(context, [COLLECTION, THIRD], mayRunTools: true);
        var estimate = registry.EstimateToolsAtStart(context.Provider, ALL, [OFFERS_ITSELF], context.ChatThread);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(estimate.Select(definition => definition.Id), Is.EquivalentTo(Ids(offer.ToolsAtStart)));
            Assert.That(estimate.Select(definition => definition.Function.DescriptionForLLM), Is.EquivalentTo(offer.ToolsAtStart.Select(tool => tool.Definition.Function.DescriptionForLLM)), "The search counts with the names of the tools.");
        }
    }

    private ToolRegistry CreateRegistryWithSearch(IReadOnlyList<IToolCollection> collections, params TestTool[] tools) => this.CreateRegistry([new CodeToolSource([..tools, new SearchToolsTool()], collections)]);

    /// <summary>
    /// A provider with a context window of its own. The default one lets the tools take THRESHOLD characters.
    /// </summary>
    private static AIStudio.Settings.Provider Provider(int contextWindow = 20_000) => ToolCapableProvider() with
    {
        CapabilityOverrides = new() { FunctionCalling = true, ContextWindowTokens = contextWindow },
    };

    /// <summary>
    /// A tool which takes exactly the given number of characters in a request.
    /// </summary>
    private static TestTool Tool(string toolId, int characters, string instructions = "", ToolActivation activation = ToolActivation.SELECTION)
    {
        var definition = Definition(toolId, activation: activation) with { SystemPromptInstructions = instructions };
        var padding = new string('x', characters - instructions.Length - definition.Function.ToCountableText().Length);
        return new(definition with { Function = definition.Function with { DescriptionForLLM = $"{definition.Function.DescriptionForLLM}{padding}" } });
    }

    /// <summary>
    /// A tool whose work the model may believe it can do on its own.
    /// </summary>
    private static TestTool ToolWithRule(string toolId) => new(Definition(toolId) with { RuleBeforeLoading = RULE, SystemPromptInstructions = $"{RULE} {INSTRUCTIONS}" });

    private static List<ToolDefinition> Definitions(ToolOffer offer) => [..offer.ToolsAtStart.Select(tool => tool.Definition)];

    private static List<string> Ids(IEnumerable<RunnableTool> tools) => [..tools.Select(tool => tool.Definition.Id)];
}