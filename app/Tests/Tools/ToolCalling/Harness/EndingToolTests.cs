using AIStudio.Settings.DataModel;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;
using AIStudio.Tools.ToolCallingSystem.ToolSearch;

namespace AIStudio.Tests.Tools.ToolCalling.Harness;

/// <summary>
/// Checks the tools which end a run once they succeeded, such as one which hands over a report.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class EndingToolTests : ToolCallingLoopTestBase
{
    private const string REPORT = "hand_over_report";
    private const string QUESTION = "ask_question";
    private const string WORK = "work";
    private const string BROKEN = "broken";
    private const string HELD_BACK = "The tool was not run, because another tool call of the same response failed.";

    private static readonly ToolCallingPolicy POLICY = new() { EndingToolIds = new HashSet<string>(StringComparer.Ordinal) { REPORT, QUESTION } };

    private readonly List<string> ranTools = [];
    private bool isReportBroken;

    [SetUp]
    public void StartAnew()
    {
        this.ranTools.Clear();
        this.isReportBroken = false;
    }

    [Test]
    public async Task ASuccessfulCallEndsTheRunWithoutAnAnswer()
    {
        var run = await this.RunAsync(CallingForever(toolName: REPORT), POLICY);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Model.Requests, Has.Count.EqualTo(1));
            Assert.That(run.Text, Is.Empty, "No notice stands in place of an answer.");
            Assert.That(run.EndsWithoutAnswer, Is.False);
            Assert.That(run.Answer.ToolInvocations.Single().Status, Is.EqualTo(ToolInvocationTraceStatus.SUCCESS));
            Assert.That(run.Answer.ToolRuntimeStatus.IsRunning, Is.False);
        }
    }

    [Test]
    public async Task TheTextBeforeTheCallStays()
    {
        var run = await this.RunAsync(new ScriptedModel([Text("I am done."), Completed("I am done.", Call(toolName: REPORT))]), POLICY);

        Assert.That(run.Text, Is.EqualTo("I am done."));
    }

    [Test]
    public async Task TheOtherCallsOfTheRoundRunFirst()
    {
        var run = await this.RunAsync(new ScriptedModel([Completed(string.Empty, Call("call-1", REPORT), Call("call-2", WORK), Call("call-3", WORK))]), POLICY);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.ranTools, Is.EqualTo(new[] { WORK, WORK, REPORT }));
            Assert.That(run.Model.Results.Select(result => result.CallId), Is.EqualTo(new[] { "call-2", "call-3", "call-1" }));
            Assert.That(run.Model.Requests, Has.Count.EqualTo(1));
        }
    }

    [TestCase(BROKEN, "{}", true, TestName = "AFailedCallHoldsTheEndBack")]
    [TestCase("unknown_tool", "{}", true, TestName = "AnUnknownToolHoldsTheEndBack")]
    [TestCase(WORK, "not JSON", false, TestName = "AnInvalidCallHoldsTheEndBack")]
    public async Task AFailureInTheSameRoundHoldsTheEndBack(string toolName, string argumentsJson, bool isValid)
    {
        var run = await this.RunAsync(new ScriptedModel(
            [Completed(string.Empty, Call("call-1", REPORT), new ToolCallingRequestedCall("call-2", toolName, argumentsJson, isValid))],
            [Completed(string.Empty, Call("call-3", REPORT))]), POLICY);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Model.Results[1], Is.EqualTo(new ScriptedToolResult("call-1", HELD_BACK, true)), "The report may claim what did just not work.");
            Assert.That(run.Model.Requests, Has.Count.EqualTo(2), "The model gets another round.");
            Assert.That(this.ranTools.Count(tool => tool is REPORT), Is.EqualTo(1));
            Assert.That(run.Answer.ToolInvocations.Single(invocation => invocation.ToolCallId is "call-1").Status, Is.EqualTo(ToolInvocationTraceStatus.BLOCKED));
        }
    }

    [Test]
    public async Task AFailureOfAnEarlierRoundHoldsNothingBack()
    {
        var run = await this.RunAsync(new ScriptedModel(
            [Completed(string.Empty, Call("call-1", BROKEN))],
            [Completed(string.Empty, Call("call-2", REPORT))]), POLICY);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Model.Requests, Has.Count.EqualTo(2));
            Assert.That(this.ranTools, Is.EqualTo(new[] { BROKEN, REPORT }));
        }
    }

    [Test]
    public async Task ABrokenReportLetsTheRunGoOn()
    {
        this.isReportBroken = true;
        var run = await this.RunAsync(new ScriptedModel(
            [Completed(string.Empty, Call("call-1", REPORT))],
            [Completed(string.Empty, Call("call-2", REPORT) with { IsValid = false })],
            [Text(ANSWER), Completed(ANSWER)]), POLICY);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Model.Requests, Has.Count.EqualTo(3));
            Assert.That(run.Model.Results, Has.All.Property(nameof(ScriptedToolResult.IsError)).True);
            Assert.That(run.Text, Is.EqualTo(ANSWER));
        }
    }

    [Test]
    public async Task TheReportRunsBeyondTheLimit()
    {
        var run = await this.RunAsync(new ScriptedModel([Completed(string.Empty, Call("call-1", REPORT), Call("call-2", WORK), Call("call-3", WORK))]), POLICY with { MaxToolCalls = 1 });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.ranTools, Is.EqualTo(new[] { WORK, REPORT }), "The second piece of work was one too many.");
            Assert.That(run.Model.Requests, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task AtTheLimitAFailureHoldsNothingBack()
    {
        var run = await this.RunAsync(new ScriptedModel([Completed(string.Empty, Call("call-1", REPORT), Call("call-2", BROKEN))]), POLICY with { MaxToolCalls = 1 });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.ranTools, Is.EqualTo(new[] { BROKEN, REPORT }), "No later round could call the tool.");
            Assert.That(run.Model.Requests, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task ABrokenReportAtTheLimitLeadsToTheLastRound()
    {
        this.isReportBroken = true;
        var run = await this.RunAsync(CallingForever(toolName: REPORT), POLICY with { MaxToolCalls = 1 });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Model.Requests.Select(request => request.MayCallTools), Is.EqualTo(new[] { true, false }));
            Assert.That(run.Text, Is.EqualTo(ANSWER));
        }
    }

    [Test]
    public async Task TheFirstSuccessIsTheLastCall()
    {
        await this.RunAsync(new ScriptedModel([Completed(string.Empty, Call("call-1", QUESTION), Call("call-2", REPORT))]), POLICY);

        Assert.That(this.ranTools, Is.EqualTo(new[] { QUESTION }));
    }

    [Test]
    public async Task ADeclinedCallHoldsTheEndBackWithoutAnotherQuestion()
    {
        // Nobody can confirm a call here, and this policy asks for every tool:
        var run = await this.RunAsync(new ScriptedModel(
            [Completed(string.Empty, Call("call-1", REPORT), Call("call-2", WORK))],
            [Text(ANSWER), Completed(ANSWER)]), POLICY, this.Offer(), approval: ToolApprovalPolicy.DEFAULT with { Mode = ToolApprovalMode.ASK_FOR_EVERY_TOOL });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.ranTools, Is.Empty);
            Assert.That(run.Model.Results[0].Content, Is.EqualTo(ToolApprovalRules.NOBODY_TO_CONFIRM));
            Assert.That(run.Model.Results[1].Content, Is.EqualTo(HELD_BACK));
        }
    }

    [Test]
    public async Task ASearchHoldsNothingBackButAToolCalledTooEarlyDoes()
    {
        var search = await this.RunAsync(new ScriptedModel([Completed(string.Empty, Call("call-1", REPORT), Call("call-2", ToolSelectionRules.SEARCH_TOOLS_TOOL_ID, """{"query": "work"}"""))]), POLICY, this.OfferWithSearch());
        var early = await this.RunAsync(new ScriptedModel(
            [Completed(string.Empty, Call("call-1", REPORT), Call("call-2", WORK))],
            [Text(ANSWER), Completed(ANSWER)]), POLICY, this.OfferWithSearch());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(search.Model.Requests, Has.Count.EqualTo(1));
            Assert.That(early.Model.Results[0].Content, Does.StartWith("This call did not run"));
            Assert.That(early.Model.Results[1].Content, Is.EqualTo(HELD_BACK));
            Assert.That(early.Model.Requests, Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task WithoutSuchARuleTheToolIsOneLikeAnyOther()
    {
        var run = await this.RunAsync(new ScriptedModel(
            [Completed(string.Empty, Call("call-1", REPORT), Call("call-2", BROKEN))],
            [Text(ANSWER), Completed(ANSWER)]), policy: null, this.Offer());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.ranTools, Is.EqualTo(new[] { REPORT, BROKEN }), "The chat keeps the order of the model.");
            Assert.That(run.Text, Is.EqualTo(ANSWER));
        }
    }

    private Task<LoopRun> RunAsync(ScriptedModel model, ToolCallingPolicy policy) => this.RunAsync(model, policy, this.Offer());

    private ToolOffer Offer() => OfferOf(this.RecordingTool(REPORT), this.RecordingTool(QUESTION), this.RecordingTool(WORK), this.RecordingTool(BROKEN));

    private ToolOffer OfferWithSearch()
    {
        var search = new SearchToolsTool();
        var work = this.RecordingTool(WORK);
        return ToolOffer.WithSearch(new(search.GetDefinition(), search), [new(Definition(REPORT), this.RecordingTool(REPORT))], [new(work.GetDefinition(), work)], []);
    }

    private TestTool RecordingTool(string toolId) => new(Definition(toolId), execute: _ =>
    {
        this.ranTools.Add(toolId);
        if (toolId is BROKEN || (toolId is REPORT && this.isReportBroken))
            throw new InvalidOperationException("It broke.");

        return new ToolExecutionResult { TextContent = RESULT };
    });
}