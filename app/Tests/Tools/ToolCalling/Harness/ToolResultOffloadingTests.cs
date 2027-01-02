using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.RAG;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;

using Microsoft.Extensions.Logging;

namespace AIStudio.Tests.Tools.ToolCalling.Harness;

/// <summary>
/// Checks what becomes of a large tool result when the caller keeps it out of the context of the model.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class ToolResultOffloadingTests : ToolCallingLoopTestBase
{
    private const int SHOWN_CHARACTERS = 10;
    private const string LONG_RESULT = "0123456789, and a page at https://example.org/behind-the-beginning which the model does not see.";
    private const string OFFLOADED_RESULT = "The result has 96 characters. It is stored under the ID `m-1`, and only its first 10 characters follow. Read more of it with `read_material`.\n\n0123456789";

    private static readonly SourcePassage PASSAGE = new() { SourceUrl = "https://example.org/", DataSourceName = "Library" };
    private static readonly FileState FILE = new("/data/notes.md", 95, DateTime.UnixEpoch);

    private ScriptedOffloader offloader = null!;
    private CancellationTokenSource stop = null!;

    [SetUp]
    public void StartAnew()
    {
        this.offloader = new(SHOWN_CHARACTERS);
        this.stop = new();
    }

    [TearDown]
    public void DisposeStop() => this.stop.Dispose();

    [Test]
    public async Task TheModelReadsTheBeginningAndHowToReadTheRest()
    {
        var run = await this.RunAsync(CallingOnce(), this.Policy(), OfferOf(Tool(result: LONG_RESULT)));
        var offered = this.offloader.Offered.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Model.Results, Is.EqualTo(new[] { new ScriptedToolResult("call-1", OFFLOADED_RESULT, false) }));
            Assert.That(offered.ToolCallId, Is.EqualTo("call-1"));
            Assert.That(offered.ToolId, Is.EqualTo(TOOL_ID));
            Assert.That(offered.Content, Is.EqualTo(LONG_RESULT));
            Assert.That(run.Text, Is.EqualTo(ANSWER));
        }
    }

    /// <summary>
    /// Somebody else may read the stored result later, whose chat knows nothing of the one the tool ran in.
    /// </summary>
    [Test]
    public async Task TheCallerLearnsWhatTheResultBringsAlongBeforeTheChatTakesItOver()
    {
        var mailbox = new OutboundDataRequirement(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES, OutboundDataOrigin.MAILBOX, "5c9e2a7b-3f1d-4e8a-b6c4-2d7f9a1e3b5c");
        var source = new Source("Library", "https://example.org/", SourceOrigin.TOOL);
        var thread = new ChatThread();
        var confidenceOfTheChat = ConfidenceLevel.HIGH;
        var policy = new ToolCallingPolicy
        {
            ResultOffloader = this.offloader = new(_ =>
            {
                confidenceOfTheChat = thread.RequiredProviderConfidence;
                return new(ScriptedOffloader.ID, SHOWN_CHARACTERS, ScriptedOffloader.READING_HINT);
            }),
        };

        await this.RunAsync(CallingOnce(), policy, OfferOf(ToolReturning(new()
        {
            TextContent = LONG_RESULT,
            Sources = [source],
            RequiredProviderConfidence = ConfidenceLevel.MEDIUM,
            RequiredDataSecurity = DataSourceSecurity.SELF_HOSTED,
            RequiredOutboundDataRestriction = mailbox,
        })), thread);

        var offered = this.offloader.Offered.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(confidenceOfTheChat, Is.EqualTo(ConfidenceLevel.NONE), "The chat is no stricter yet, so the caller has to take what the result demands from the result.");
            Assert.That(offered.Restrictions.ProviderConfidence, Is.EqualTo(ConfidenceLevel.MEDIUM));
            Assert.That(offered.Restrictions.DataSecurity, Is.EqualTo(DataSourceSecurity.SELF_HOSTED));
            Assert.That(offered.Restrictions.OutboundData, Is.EqualTo(mailbox));
            Assert.That(offered.Sources, Is.EqualTo(new[] { source }));
            Assert.That(offered.ReturnedWebAddresses, Is.EqualTo(new[] { "https://example.org:443/behind-the-beginning" }));
        }
    }

    [Test]
    public async Task TheTraceShowsWhatTheModelRead()
    {
        var run = await this.RunAsync(CallingOnce(), this.Policy(), OfferOf(ToolReturning(new() { JsonContent = new JsonObject { ["text"] = LONG_RESULT } })));
        var trace = run.Answer.ToolInvocations.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(trace.Status, Is.EqualTo(ToolInvocationTraceStatus.SUCCESS));
            Assert.That(trace.Result, Is.EqualTo(run.Model.Results.Single().Content));
            Assert.That(trace.JsonResult, Is.Null, "The whole result must not stay in memory along with the chat.");
        }
    }

    [Test]
    public async Task ASmallResultStaysWhole()
    {
        var run = await this.RunAsync(CallingOnce(), this.Policy(), OfferOf(Tool()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.offloader.Offered, Has.Count.EqualTo(1), "How large is too large, only the caller knows.");
            Assert.That(run.Model.Results.Single().Content, Is.EqualTo(RESULT));
            Assert.That(run.Answer.ToolInvocations.Single().Result, Is.EqualTo(RESULT));
        }
    }

    [Test]
    public async Task OnlyWhatTheModelReadCountsAsReceived()
    {
        var source = new Source("Library", "https://example.org/", SourceOrigin.TOOL);
        var result = new ToolExecutionResult { TextContent = LONG_RESULT, Sources = [source], Passages = [PASSAGE] };

        var whole = await this.RunAsync(CallingOnce(), policy: null, OfferOf(ToolReturning(result)));
        var offloaded = await this.RunAsync(CallingOnce(), this.Policy(), OfferOf(ToolReturning(result)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(whole.Chunks[^1].Passages, Is.EqualTo(new[] { PASSAGE }));
            Assert.That(offloaded.Chunks[^1].Passages, Is.Empty);
            Assert.That(offloaded.Chunks[^1].Sources, Has.Count.EqualTo(1), "The answer rests on the source all the same.");
            Assert.That(this.offloader.Offered.Single().Passages, Is.EqualTo(new[] { PASSAGE }), "Whoever reads the rest later needs them.");
        }
    }

    [TestCase(false, 1, TestName = "AWholeFileCountsAsRead")]
    [TestCase(true, 0, TestName = "AnOffloadedFileDoesNotCountAsRead")]
    public async Task AFileCountsAsReadOnlyWhenTheModelGotIt(bool isOffloaded, int expectedParts)
    {
        var knownParts = 0;
        var reading = ToolReturning(new() { TextContent = LONG_RESULT, KnownFileContents = [new KnownFileContent(FILE, [KnownFilePart.WHOLE_FILE])] });
        var writing = new TestTool(Definition("write"), execute: context =>
        {
            knownParts = context.KnownFileContents.FindParts(FILE).Count;
            return new() { TextContent = RESULT };
        });

        await this.RunAsync(
            new ScriptedModel([Completed(string.Empty, Call())], [Completed(string.Empty, Call("call-2", "write"))], [Text(ANSWER), Completed(ANSWER)]),
            isOffloaded ? this.Policy() : null,
            OfferOf(reading, writing));

        Assert.That(knownParts, Is.EqualTo(expectedParts));
    }

    [Test]
    public async Task WhatTheToolBroughtIntoTheChatStays()
    {
        var thread = new ChatThread();
        await this.RunAsync(CallingOnce(), this.Policy(), OfferOf(ToolReturning(new() { TextContent = LONG_RESULT, RequiredProviderConfidence = ConfidenceLevel.MEDIUM })), thread);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(thread.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.MEDIUM));
            Assert.That(thread.RuntimeWebAddressesFromTools, Is.EqualTo(new[] { "https://example.org:443/behind-the-beginning" }), "The tool did return it, and the model may read it later.");
        }
    }

    [Test]
    public async Task OnlyWhatTheModelGetsCountsToTheLimit()
    {
        var policy = new ToolCallingPolicy { MaxToolCalls = 3, MaxToolResultCharacters = 2 * LONG_RESULT.Length };
        var longResult = string.Concat(Enumerable.Repeat(LONG_RESULT, 4));

        var whole = await this.RunAsync(CallingForever(), policy, OfferOf(Tool(result: longResult)));
        var offloaded = await this.RunAsync(CallingForever(), policy with { MaxToolResultCharacters = 1_000, ResultOffloader = this.offloader }, OfferOf(Tool(result: longResult)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(whole.Model.Results, Has.Count.EqualTo(1), "The first result used the limit up.");
            Assert.That(offloaded.Model.Results, Has.Count.EqualTo(3), "Three whole results would have been too much.");
        }
    }

    [Test]
    public async Task AFailedCallStaysWhole()
    {
        var run = await this.RunAsync(CallingOnce(), this.Policy(), OfferOf(new TestTool(Definition(), execute: _ => throw new InvalidOperationException(LONG_RESULT))));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.offloader.Offered, Is.Empty);
            Assert.That(run.Model.Results.Single().Content, Does.Contain(LONG_RESULT));
            Assert.That(run.Model.Results.Single().IsError, Is.True);
        }
    }

    [Test]
    public async Task AToolWhichEndsTheRunIsNotAskedAbout()
    {
        await this.RunAsync(CallingForever(), this.Policy() with { EndingToolIds = new HashSet<string>(StringComparer.Ordinal) { TOOL_ID } }, OfferOf(Tool(result: LONG_RESULT)));

        Assert.That(this.offloader.Offered, Is.Empty);
    }

    [Test]
    public async Task WhenTheCallerFailsTheModelGetsEverything()
    {
        var log = new LoopLog();
        var policy = new ToolCallingPolicy { ResultOffloader = new ScriptedOffloader(_ => throw new IOException("The disk is full.")) };
        var run = await this.RunAsync(CallingOnce(), policy, OfferOf(Tool(result: LONG_RESULT)), log: log);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Model.Results.Single(), Is.EqualTo(new ScriptedToolResult("call-1", LONG_RESULT, false)));
            Assert.That(run.Text, Is.EqualTo(ANSWER));
            Assert.That(log.Entries.Single(entry => entry.Level is LogLevel.Error).Exception, Is.TypeOf<IOException>());
        }
    }

    [Test]
    public async Task AStopMeanwhileEndsTheRun()
    {
        var model = CallingForever();
        var policy = new ToolCallingPolicy
        {
            ResultOffloader = new ScriptedOffloader(_ =>
            {
                this.stop.Cancel();
                throw new OperationCanceledException(this.stop.Token);
            }),
        };

        using (Assert.EnterMultipleScope())
        {
            await Assert.ThatAsync(() => this.RunAsync(model, policy, OfferOf(Tool(result: LONG_RESULT)), token: this.stop.Token), Throws.InstanceOf<OperationCanceledException>(), "As when the tool itself is stopped.");
            Assert.That(model.Requests, Has.Count.EqualTo(1));
        }
    }

    [TestCase(0, "", TestName = "NothingShown")]
    [TestCase(-5, "", TestName = "ANegativeNumberShowsNothing")]
    [TestCase(3, "ab", TestName = "ASurrogatePairStaysWhole")]
    [TestCase(4, "ab😀", TestName = "AWholeSurrogatePairIsShown")]
    [TestCase(1_000, "ab😀cd", TestName = "MoreThanThereIsShowsEverything")]
    public async Task TheBeginningEndsWhereACharacterEnds(int shownCharacters, string expectedBeginning)
    {
        var policy = new ToolCallingPolicy { ResultOffloader = new ScriptedOffloader(_ => new(ScriptedOffloader.ID, shownCharacters, ScriptedOffloader.READING_HINT)) };
        var run = await this.RunAsync(CallingOnce(), policy, OfferOf(Tool(result: "ab😀cd")));

        Assert.That(run.Model.Results.Single().Content, Is.EqualTo($"The result has 6 characters. It is stored under the ID `m-1`, and only its first {expectedBeginning.Length} characters follow. {ScriptedOffloader.READING_HINT}\n\n{expectedBeginning}"));
    }

    [Test]
    public async Task TheModelLearnsFirstThatTheUserChangedTheCall()
    {
        const string CHANGED = """{"query":"chosen by the user"}""";
        var model = CallingOnce();
        var answer = new ContentText();
        var tool = new TestTool(Definition(), execute: _ => new() { TextContent = LONG_RESULT })
        {
            ApprovalRequirement = ToolApprovalRequirement.ALWAYS,
            Adjust = (_, _) => new()
            {
                Kind = ToolCallAdjustmentKind.FOLDER,
                ApplyAsync = _ => Task.FromResult(ToolCallAdjustmentResult.Adjusted(CHANGED)),
            },
        };

        answer.StreamingEvent = async () =>
        {
            if (answer.PendingToolApproval is { IsAnswered: false } request)
            {
                await request.AdjustAsync("another folder");
                request.Answer(ToolApprovalDecision.RUN);
            }
        };

        await this.RunIntoAsync([], answer, model, this.Policy(), OfferOf(tool), new ChatThread { RuntimeAsksForToolApproval = true });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.offloader.Offered.Single().Content, Is.EqualTo(LONG_RESULT), "The stored result is the one of the tool.");
            Assert.That(model.Results.Single().Content, Is.EqualTo(ToolApprovalRules.WithArgumentsChangedByUser(CHANGED, OFFLOADED_RESULT)));
        }
    }

    private ToolCallingPolicy Policy() => new() { ResultOffloader = this.offloader };

    private static ScriptedModel CallingOnce() => new([Completed(string.Empty, Call())], [Text(ANSWER), Completed(ANSWER)]);

    private static TestTool ToolReturning(ToolExecutionResult result) => new(Definition(), execute: _ => result);

    private sealed class LoopLog : LogRecorder, ILogger<ToolCallingLoop>;
}