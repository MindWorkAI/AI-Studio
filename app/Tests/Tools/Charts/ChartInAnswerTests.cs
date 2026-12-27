using System.Runtime.CompilerServices;

using AIStudio.Chat;
using AIStudio.Chat.Charts;
using AIStudio.Provider;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Charts;

/// <summary>
/// Checks how a chart which a tool returns reaches the answer: at the place of the call, with its anchor and its
/// table in the text.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class ChartInAnswerTests : ToolRegistryTestBase
{
    private const string PREAMBLE = "Here is the chart:";
    private const string ANSWER = "Q2 was the strongest quarter.";
    private const string NO_ANSWER = "did not return a final answer";

    private static ChatChartSpec Spec(string title = "Sales 2025") => ChatChartValidator.Check(new ChatChartSpec
    {
        Type = ChatChartType.BAR,
        Title = title,
        X = ["Q1", "Q2"],
        Series = [new() { Name = "Product A", Data = [12, 15] }],
    }).Spec!;

    private static string MarkdownOf(string id, string title = "Sales 2025") => ChatChartMarkdown.ToMarkdown(new ChatChart { Id = id, Spec = Spec(title) });

    [Test]
    public async Task TheChartStandsWhereTheModelCalledTheTool()
    {
        var answer = await this.Run(new ScriptedAdapter(
            [Text(PREAMBLE), Completed(PREAMBLE, [Call("call-1")])],
            [Text(ANSWER), Completed(ANSWER)]), _ => Chart());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Text, Is.EqualTo($"{PREAMBLE}\n\n{MarkdownOf("c1")}\n\n{ANSWER}"));
            Assert.That(answer.Charts, Has.Count.EqualTo(1));
            Assert.That(answer.Charts[0].Id, Is.EqualTo("c1"));
            Assert.That(answer.Charts[0].ToolCallId, Is.EqualTo("call-1"));
            Assert.That(answer.Charts[0].Spec.Title, Is.EqualTo("Sales 2025"));
        }
    }

    [Test]
    public async Task AChartAtTheStartNeedsNoSeparator()
    {
        var answer = await this.Run(new ScriptedAdapter(
            [Completed(string.Empty, [Call("call-1")])],
            [Text(ANSWER), Completed(ANSWER)]), _ => Chart());

        Assert.That(answer.Text, Is.EqualTo($"{MarkdownOf("c1")}\n\n{ANSWER}"));
    }

    [Test]
    public async Task AChartIsAnAnswerAlthoughTheModelSaysNothingMore()
    {
        var answer = await this.Run(new ScriptedAdapter(
            [Completed(string.Empty, [Call("call-1")])],
            [Completed(string.Empty)]), _ => Chart());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Text, Is.EqualTo(MarkdownOf("c1")));
            Assert.That(answer.Text, Does.Not.Contain(NO_ANSWER), "The user sees the chart, so the answer did not end without one.");
            Assert.That(answer.EndedWithoutAnswer, Is.False);
        }
    }

    [Test]
    public async Task AChartStaysWhenLaterTextIsTakenBack()
    {
        var discarded = await this.Run(new ScriptedAdapter(
            [Text(PREAMBLE), Completed(PREAMBLE, [Call("call-1")])],
            [Text("Unusable words"), ToolCallingStreamEvent.RoundDiscarded("synthetic_reason")],
            [Text(ANSWER), Completed(ANSWER)]), _ => Chart());

        var declined = await this.Run(new ScriptedAdapter(
            [Text(PREAMBLE), Completed(PREAMBLE, [Call("call-1")])],
            [Text("Words before the refusal"), EndedEarly(EarlyAnswerEndReason.REFUSAL, "Words before the refusal")]), _ => Chart());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(discarded.Text, Is.EqualTo($"{PREAMBLE}\n\n{MarkdownOf("c1")}\n\n{ANSWER}"), "Only the text of the discarded attempt goes away.");
            Assert.That(discarded.Charts, Has.Count.EqualTo(1));
            Assert.That(declined.Text, Is.EqualTo($"{PREAMBLE}\n\n{MarkdownOf("c1")}"), "Only the text of the declined round goes away.");
            Assert.That(declined.Charts, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task AChartIsAnAnswerAlthoughTheNextRoundEndsBeforeItsFirstWord()
    {
        var answer = await this.Run(new ScriptedAdapter(
            [Completed(string.Empty, [Call("call-1")])],
            [EndedEarly(EarlyAnswerEndReason.OUTPUT_LIMIT, string.Empty)]), _ => Chart());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Text, Is.EqualTo(MarkdownOf("c1")));
            Assert.That(answer.EndedWithoutAnswer, Is.False, "The user sees the chart.");
            Assert.That(answer.EarlyEnd, Is.Not.Null, "The chat still says why nothing follows.");
        }
    }

    [Test]
    public async Task EveryChartOfAnAnswerGetsAnIdOfItsOwn()
    {
        var titles = new Queue<string>(["First", "Second"]);
        var answer = await this.Run(new ScriptedAdapter(
            [Completed(string.Empty, [Call("call-1"), Call("call-2")])],
            [Text(ANSWER), Completed(ANSWER)]), _ => Chart(titles.Dequeue()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Charts.Select(chart => chart.Id), Is.EqualTo(new[] { "c1", "c2" }));
            Assert.That(answer.Charts.Select(chart => chart.ToolCallId), Is.EqualTo(new[] { "call-1", "call-2" }));
            Assert.That(answer.Text, Is.EqualTo($"{MarkdownOf("c1", "First")}\n\n{MarkdownOf("c2", "Second")}\n\n{ANSWER}"));
        }
    }

    [Test]
    public async Task AnAnswerWhichIsContinuedKeepsTheIdsOfItsCharts()
    {
        var earlier = new ChatChart { Id = "c1", ToolCallId = "call-0", Spec = Spec("Earlier") };
        var answer = new ContentText { Text = ChatChartMarkdown.ToMarkdown(earlier), Charts = [earlier] };

        await this.Run(new ScriptedAdapter(
            [Completed(string.Empty, [Call("call-1")])],
            [Completed(string.Empty)]), _ => Chart(), answer);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Charts.Select(chart => chart.Id), Is.EqualTo(new[] { "c1", "c2" }));
            Assert.That(answer.Text, Is.EqualTo($"{ChatChartMarkdown.ToMarkdown(earlier)}\n\n{MarkdownOf("c2")}"), "The anchor of the new chart stands on a line of its own, after the text the answer already had.");
        }
    }

    [Test]
    public async Task AChartAfterTheTextOfAContinuedAnswerIsFound()
    {
        var answer = new ContentText { Text = "The earlier part of the answer." };

        await this.Run(new ScriptedAdapter(
            [Completed(string.Empty, [Call("call-1")])],
            [Completed(string.Empty)]), _ => Chart(), answer);

        var plan = MarkdownRenderPlanner.Build(answer.Text);
        Assert.That(plan.Segments.Select(segment => segment.ChartId), Does.Contain("c1"), "The chat finds the anchor only on a line of its own.");
    }

    [Test]
    public async Task AResultWithoutAChartAddsNothing()
    {
        var answer = await this.Run(new ScriptedAdapter(
            [Text(PREAMBLE), Completed(PREAMBLE, [Call("call-1")])],
            [Text(ANSWER), Completed(ANSWER)]), _ => new ToolExecutionResult { TextContent = "No chart." });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Text, Is.EqualTo($"{PREAMBLE}\n\n{ANSWER}"));
            Assert.That(answer.Charts, Is.Empty);
        }
    }

    [Test]
    public async Task TheModelReadsTheResultButNeverTheTable()
    {
        var adapter = new ScriptedAdapter(
            [Completed(string.Empty, [Call("call-1")])],
            [Text(ANSWER), Completed(ANSWER)]);

        await this.Run(adapter, _ => Chart());

        Assert.That(adapter.RecordedResults, Is.EqualTo(new[] { "shown" }), "The table is part of the answer for the user and for later messages, not of the tool result.");
    }

    [Test]
    public void ANewRunKeepsOnlyTheChartsWhoseAnchorsAreStillInTheText()
    {
        var kept = new ChatChart { Id = "c1", Spec = Spec() };
        var lost = new ChatChart { Id = "c2", Spec = Spec() };
        var answer = new ContentText { Text = ChatChartMarkdown.ToMarkdown(kept), Charts = [kept, lost] };

        answer.BeginToolRun();

        Assert.That(answer.Charts.Select(chart => chart.Id), Is.EqualTo(new[] { "c1" }));
    }

    private static ToolExecutionResult Chart(string title = "Sales 2025") => new() { TextContent = "shown", Chart = Spec(title) };

    private async Task<ContentText> Run(ScriptedAdapter adapter, Func<ToolExecutionContext, ToolExecutionResult> execute, ContentText? answer = null)
    {
        answer ??= new ContentText();
        var tool = new TestTool(Definition(), execute: execute) { OutboundData = ToolOutboundData.NONE };
        var context = new ToolCallingLoopContext
        {
            ChatThread = new ChatThread(),
            Offer = OfferOf(tool),
            ToolExecutor = this.CreateToolExecutor(),
            Provider = new NoProvider(),
            CurrentAssistantContent = answer,
            ProviderInstanceName = "Test provider",
            ProviderType = LLMProviders.NONE,
            ModelId = "test-model",
        };

        await foreach (var chunk in new ToolCallingLoop(NullLogger<ToolCallingLoop>.Instance).RunAsync(adapter, context))
            answer.ApplyStreamChunk(chunk, "test-model", blockCount: 2);

        return answer;
    }

    private static ToolCallingStreamEvent Text(string text) => ToolCallingStreamEvent.TextDelta(text);

    private static ToolCallingStreamEvent Completed(string text, IReadOnlyList<ToolCallingRequestedCall>? calls = null) =>
        ToolCallingStreamEvent.RoundCompleted(new ToolCallingRound(text, calls ?? [], []));

    private static ToolCallingStreamEvent EndedEarly(EarlyAnswerEndReason reason, string text) =>
        ToolCallingStreamEvent.RoundCompleted(new ToolCallingRound(text, [], []) { EarlyEnd = EarlyAnswerEnd.Of(reason, "synthetic_reason", string.Empty) });

    private static ToolCallingRequestedCall Call(string callId) => new(callId, TOOL_ID, "{}", true);

    /// <summary>
    /// An adapter which plays back a script of events, one list per round.
    /// </summary>
    private sealed class ScriptedAdapter(params IReadOnlyList<ToolCallingStreamEvent>[] rounds) : IToolCallingProviderAdapter
    {
        private readonly Queue<IReadOnlyList<ToolCallingStreamEvent>> remainingRounds = new(rounds);

        /// <summary>
        /// The tool results the loop handed back, in the order it did.
        /// </summary>
        public List<string> RecordedResults { get; } = [];

        /// <inheritdoc />
        public IReadOnlyList<string> RecordedRequestTexts => [];

        /// <inheritdoc />
        public async IAsyncEnumerable<ToolCallingStreamEvent> ExecuteRoundAsync(string? finalResponseInstruction, bool mayCallTools, [EnumeratorCancellation] CancellationToken token = default)
        {
            await Task.Yield();
            if (this.remainingRounds.Count is 0)
                yield break;

            foreach (var streamEvent in this.remainingRounds.Dequeue())
                yield return streamEvent;
        }

        /// <inheritdoc />
        public void RecordAssistantTurn()
        {
        }

        /// <inheritdoc />
        public void RecordToolResult(string callId, string content, bool isError = false) => this.RecordedResults.Add(content);

        /// <inheritdoc />
        public void RecordLoadedTools(string callId, string content, IReadOnlyList<RunnableTool> loadedTools) => this.RecordedResults.Add(content);
    }
}