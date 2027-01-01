using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;
using AIStudio.Tools.ToolCallingSystem.ToolSearch;

namespace AIStudio.Tests.Tools.ToolCalling.Harness;

/// <summary>
/// Checks that the limits of a run come from its caller, and that the chat keeps its own.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class ToolCallingPolicyTests : ToolCallingLoopTestBase
{
    private const string NOTE = "Write a short note on how far you got.";

    [Test]
    public void TheChatKeepsToItsLimits()
    {
        var policy = ContextOf(new ChatThread()).Policy;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(policy, Is.SameAs(ToolCallingPolicy.CHAT), "Whoever sets no rules gets those of the chat.");
            Assert.That(policy.MaxToolCalls, Is.EqualTo(ToolSelectionRules.MAX_TOOL_CALLS).And.EqualTo(15));
            Assert.That(policy.MaxToolResultCharacters, Is.EqualTo(ToolSelectionRules.MAX_TOOL_RESULT_CHARACTERS).And.EqualTo(300_000));
            Assert.That(policy.MaxToolSearches, Is.EqualTo(ToolSearchRules.MAX_SEARCHES).And.EqualTo(5));
            Assert.That(policy.LimitInstruction, Is.Null);
        }
    }

    [Test]
    public async Task TheChatReadsTheSameTextsAtItsLimits()
    {
        //
        // Word for word, since a text which changes may change how a model behaves, and nobody would notice it here:
        //
        const string CALLS = "The maximum of 15 tool calls has been reached. No more tools are available. Provide the best possible final answer to the user based on the tool results already available.";
        const string CHARACTERS = "The maximum total of 300000 characters across tool call results has been exceeded. Do not make any more tool calls. Provide the best possible final answer to the user based on the tool results already available.";
        const string SEARCHES = "This search did not run, because the maximum of 5 tool searches for one answer has been reached. The tools loaded so far stay available.";

        var manyCalls = await this.RunAsync(CallingForever(callsPerRound: 16), policy: null, OfferOf(Tool()));
        var longResult = await this.RunAsync(CallingForever(callsPerRound: 2), policy: null, OfferOf(Tool(result: new string('x', 300_001))));
        var manySearches = await this.RunAsync(CallingForever(toolName: ToolSelectionRules.SEARCH_TOOLS_TOOL_ID), policy: null, await this.SearchableOfferAsync());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(manyCalls.Model.Requests[^1].Instruction, Is.EqualTo(CALLS));
            Assert.That(manyCalls.Model.Results[^1], Is.EqualTo(new ScriptedToolResult("call-1-16", CALLS, false)), "The call beyond the limit reads the same.");
            Assert.That(longResult.Model.Requests[^1].Instruction, Is.EqualTo(CHARACTERS));
            Assert.That(longResult.Model.Results[^1], Is.EqualTo(new ScriptedToolResult("call-1-2", CHARACTERS, false)));
            Assert.That(manySearches.Model.Results[5], Is.EqualTo(new ScriptedToolResult("call-6-1", SEARCHES, true)));
        }
    }

    [TestCase(0)]
    [TestCase(2)]
    [TestCase(40)]
    public async Task ACallerSetsHowManyToolsItsRunMayCall(int maxToolCalls)
    {
        var run = await this.RunAsync(CallingForever(), new ToolCallingPolicy { MaxToolCalls = maxToolCalls }, OfferOf(Tool()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Answer.ToolInvocations, Has.Count.EqualTo(maxToolCalls));
            Assert.That(run.Model.Requests, Has.Count.EqualTo(maxToolCalls + 1));
            Assert.That(run.Model.Requests[^1].MayCallTools, Is.False);
            Assert.That(run.Model.Requests[^1].Instruction, Does.StartWith($"The maximum of {maxToolCalls} tool calls has been reached."));
            Assert.That(run.Text, Is.EqualTo(ANSWER));
        }
    }

    [Test]
    public async Task ACallerSetsHowLongTheResultsMayBe()
    {
        // Two results reach the limit exactly, which is still fine, and the third one exceeds it:
        var run = await this.RunAsync(CallingForever(), new ToolCallingPolicy { MaxToolResultCharacters = RESULT.Length * 2 }, OfferOf(Tool()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Answer.ToolInvocations, Has.Count.EqualTo(3));
            Assert.That(run.Model.Requests[^1].Instruction, Does.StartWith($"The maximum total of {RESULT.Length * 2} characters across tool call results has been exceeded."));
        }
    }

    [Test]
    public async Task ACallerSetsHowOftenTheModelMaySearchItsTools()
    {
        var run = await this.RunAsync(CallingForever(toolName: ToolSelectionRules.SEARCH_TOOLS_TOOL_ID), new ToolCallingPolicy { MaxToolSearches = 1, MaxToolCalls = 1 }, await this.SearchableOfferAsync());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Model.Results, Has.Count.EqualTo(2), "The second search is one too many and uses up the only call.");
            Assert.That(run.Model.Results[1].Content, Does.StartWith("This search did not run, because the maximum of 1 tool searches"));
        }
    }

    [Test]
    public async Task ACallerMayAskForSomethingElseThanAnAnswerAtTheLimit()
    {
        var calls = await this.RunAsync(CallingForever(callsPerRound: 3), new ToolCallingPolicy { MaxToolCalls = 2, LimitInstruction = NOTE }, OfferOf(Tool()));
        var characters = await this.RunAsync(CallingForever(callsPerRound: 2), new ToolCallingPolicy { MaxToolResultCharacters = 1, LimitInstruction = NOTE }, OfferOf(Tool()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(calls.Model.Requests.Select(request => request.Instruction), Is.EqualTo(new[] { null, NOTE }));
            Assert.That(calls.Model.Results[^1].Content, Is.EqualTo("The tool was not run, because the maximum of 2 tool calls has been reached."), "The instruction of the caller would not say what became of the call.");
            Assert.That(characters.Model.Requests[^1].Instruction, Is.EqualTo(NOTE));
            Assert.That(characters.Model.Results[^1].Content, Is.EqualTo("The tool was not run, because the maximum total of 1 characters across tool call results has been exceeded."));
        }
    }

    [Test]
    public void TheRulesAreNotStoredWithTheChat()
    {
        var thread = new ChatThread { RuntimeToolCallingPolicy = new() { LimitInstruction = NOTE } };
        var json = JsonSerializer.Serialize(thread, WorkspaceBehaviour.JSON_OPTIONS);

        Assert.That(json, Does.Not.Contain(nameof(ChatThread.RuntimeToolCallingPolicy)).And.Not.Contain(NOTE));
    }

    private static ToolCallingLoopContext ContextOf(ChatThread thread) => new()
    {
        ChatThread = thread,
        Offer = ToolOffer.EMPTY,
        ToolExecutor = null!,
        Provider = new NoProvider(),
        ProviderInstanceName = string.Empty,
        ProviderType = LLMProviders.NONE,
        ModelId = string.Empty,
    };

    /// <summary>
    /// Offers a tool to a model whose context window is so small that it has to search for it.
    /// </summary>
    private Task<ToolOffer> SearchableOfferAsync()
    {
        var registry = this.CreateRegistry([new CodeToolSource([Tool(), new SearchToolsTool()], [])]);
        var provider = ToolCapableProvider() with { CapabilityOverrides = new() { FunctionCalling = true, ContextWindowTokens = 10 } };
        return registry.GetOfferAsync(this.ContextFor(provider), [TOOL_ID], mayRunTools: true);
    }
}