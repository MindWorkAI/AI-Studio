using AIStudio.Provider;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;
using AIStudio.Tools.ToolCallingSystem.ToolSearch;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks what a request offers when a harness drives its thread: the control tools first, and of all others only the allowed ones.
/// </summary>
/// <remarks>
/// A run of an agent hands in its plan and its report through control tools, so it could not even end without them. What
/// else its model gets is decided tool by tool, since a role may need only a part of a collection.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ControlToolOfferTests : ToolRegistryTestBase
{
    private const string REPORT = "hand_in_report";
    private const string DELEGATE = "delegate_work";
    private const string FIRST = "first_tool";
    private const string SECOND = "second_tool";
    private const string OFFERS_ITSELF = "tool_from_the_chat";
    private const string COLLECTION = "test_collection";

    /// <summary>
    /// So many characters take more of the context window than a request may fill with tools.
    /// </summary>
    private const int TOO_MANY_CHARACTERS = 40_000;

    private static readonly string[] CONTROL_TOOLS = [REPORT, DELEGATE];

    [Test]
    public async Task TheControlToolsComeFirstInTheOrderOfTheHarness()
    {
        var registry = this.CreateRegistry(Tool(FIRST), Control(DELEGATE), Control(REPORT), Tool(OFFERS_ITSELF, ToolActivation.CONTEXT));

        var offer = await registry.GetOfferAsync(this.ContextWith(new Harness(CONTROL_TOOLS, FIRST, OFFERS_ITSELF)), [FIRST], mayRunTools: true);

        Assert.That(Ids(offer.ToolsAtStart), Is.EqualTo(new[] { REPORT, DELEGATE, FIRST, OFFERS_ITSELF }), "Anthropic counts its limit for strict tools in this order, so the control tools have to come first.");
    }

    [Test]
    public async Task WithoutAHarnessNobodyGetsAControlTool()
    {
        var registry = this.CreateRegistry(Tool(FIRST), Control(REPORT));

        var offer = await registry.GetOfferAsync(this.ContextFor(ToolCapableProvider()), [FIRST, REPORT], mayRunTools: true);

        Assert.That(Ids(offer.Tools), Is.EqualTo(new[] { FIRST }));
    }

    [Test]
    public async Task TheHarnessPicksSingleToolsOutOfACollection()
    {
        var registry = this.CreateRegistry([new TestCollection(COLLECTION, ConfidenceLevel.NONE, FIRST, SECOND)], Tool(FIRST), Tool(SECOND), Control(REPORT));

        var offer = await registry.GetOfferAsync(this.ContextWith(new Harness([REPORT], FIRST)), [COLLECTION], mayRunTools: true);

        Assert.That(Ids(offer.Tools), Is.EqualTo(new[] { REPORT, FIRST }));
    }

    [Test]
    public async Task AToolWhichOffersItselfNeedsTheHarnessAsWell()
    {
        var registry = this.CreateRegistry(Tool(FIRST), Tool(OFFERS_ITSELF, ToolActivation.CONTEXT), Control(REPORT));

        var offer = await registry.GetOfferAsync(this.ContextWith(new Harness([REPORT], FIRST)), [FIRST], mayRunTools: true);

        Assert.That(Ids(offer.Tools), Is.EqualTo(new[] { REPORT, FIRST }));
    }

    [Test]
    public async Task AllowingAToolDoesNotSelectIt()
    {
        var registry = this.CreateRegistry(Tool(FIRST), Tool(SECOND), Control(REPORT));

        var offer = await registry.GetOfferAsync(this.ContextWith(new Harness([REPORT], FIRST, SECOND)), [FIRST], mayRunTools: true);

        Assert.That(Ids(offer.Tools), Is.EqualTo(new[] { REPORT, FIRST }), "Otherwise, a run would get a tool its session left out.");
    }

    [Test]
    public async Task AHarnessCannotTurnAnyToolIntoAControlTool()
    {
        var unavailable = Control(DELEGATE);
        unavailable.IsAvailable = false;
        var registry = this.CreateRegistry(Tool(FIRST), Control(REPORT), unavailable);

        var offer = await registry.GetOfferAsync(this.ContextWith(new Harness([FIRST, "tool_nobody_knows", DELEGATE, REPORT])), [], mayRunTools: true);

        Assert.That(Ids(offer.Tools), Is.EqualTo(new[] { REPORT }), "A tool which has to be selected passes the checks of a selection, or it does not run.");
    }

    [Test]
    public async Task AControlToolStaysInItsComponent()
    {
        var elsewhere = new TestTool(Definition(DELEGATE, visibleInChat: false, activation: ToolActivation.HARNESS));
        var registry = this.CreateRegistry(Control(REPORT), elsewhere);

        var offer = await registry.GetOfferAsync(this.ContextWith(new Harness(CONTROL_TOOLS)), [], mayRunTools: true);

        Assert.That(Ids(offer.Tools), Is.EqualTo(new[] { REPORT }));
    }

    [Test]
    public async Task TheListsOfSwitchedOffToolsLeaveTheControlToolsAlone()
    {
        this.SettingsManager.ConfigurationData.Tools.DisabledToolIds = [REPORT, FIRST];
        this.SettingsManager.ConfigurationData.Tools.UserDisabledToolIds = [DELEGATE];
        var registry = this.CreateRegistry(Tool(FIRST), Control(REPORT), Control(DELEGATE));

        var offer = await registry.GetOfferAsync(this.ContextWith(new Harness(CONTROL_TOOLS, FIRST)), [FIRST], mayRunTools: true);

        Assert.That(Ids(offer.Tools), Is.EqualTo(CONTROL_TOOLS), "A run which may not report could never end.");
    }

    [Test]
    public async Task WithoutAnyToolsThereAreNoControlToolsEither()
    {
        this.SettingsManager.ConfigurationData.Tools.EnableTools = false;
        var registry = this.CreateRegistry(Control(REPORT));

        var offer = await registry.GetOfferAsync(this.ContextWith(new Harness([REPORT])), [], mayRunTools: true);

        Assert.That(offer.IsEmpty, Is.True);
    }

    [Test]
    public async Task TheModelNeverHasToSearchAControlTool()
    {
        IToolImplementation[] tools =
        [
            Tool(FIRST, characters: TOO_MANY_CHARACTERS),
            Tool(SECOND, characters: TOO_MANY_CHARACTERS),
            Tool(OFFERS_ITSELF, ToolActivation.CONTEXT),
            Control(DELEGATE),
            Control(REPORT),
            new SearchToolsTool(),
        ];

        var registry = this.CreateRegistry([new CodeToolSource(tools, [])]);

        var offer = await registry.GetOfferAsync(this.ContextWith(new Harness(CONTROL_TOOLS, FIRST, OFFERS_ITSELF)), [FIRST, SECOND], mayRunTools: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Ids(offer.ToolsAtStart), Is.EqualTo(new[] { ToolSelectionRules.SEARCH_TOOLS_TOOL_ID, REPORT, DELEGATE, OFFERS_ITSELF }));
            Assert.That(Ids(offer.DeferredTools), Is.EqualTo(new[] { FIRST }));
            Assert.That(offer.SearchableTools.Select(tool => tool.ToolId), Is.EqualTo(new[] { FIRST }), "The search finds neither a control tool nor one the harness does not allow.");
        }
    }

    private ToolResolutionContext ContextWith(IToolHarness harness)
    {
        var provider = ToolCapableProvider() with { CapabilityOverrides = new() { FunctionCalling = true, ContextWindowTokens = 20_000 } };
        var context = this.ContextFor(provider);
        context.ChatThread.RuntimeToolHarness = harness;
        return context;
    }

    private static TestTool Control(string toolId) => Tool(toolId, ToolActivation.HARNESS);

    private static TestTool Tool(string toolId, ToolActivation activation = ToolActivation.SELECTION, int characters = 0) => new(Definition(toolId, activation: activation) with { SystemPromptInstructions = new string('x', characters) })
    {
        OutboundData = ToolOutboundData.NONE,
    };

    private static string[] Ids(IEnumerable<RunnableTool> tools) => [..tools.Select(tool => tool.Definition.Id)];

    private sealed class Harness(IReadOnlyList<string> controlToolIds, params string[] allowedToolIds) : IToolHarness
    {
        public IReadOnlyList<string> ControlToolIds => controlToolIds;

        public IReadOnlySet<string> AllowedToolIds { get; } = allowedToolIds.ToHashSet(StringComparer.Ordinal);
    }
}