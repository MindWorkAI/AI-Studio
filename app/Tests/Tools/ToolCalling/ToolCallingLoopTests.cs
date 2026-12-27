using System.Runtime.CompilerServices;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks what the tool calling loop puts on screen while a model works through its tools.
/// </summary>
/// <remarks>
/// Two things decide whether this loop behaves: every word the model writes has to arrive, and it
/// has to arrive once. Both used to be free -- the round's text was shown at its end, and there
/// was nothing else it could have come from. Now the text streams out while the round runs and
/// the round still reports it afterwards, so the one thing that must never happen is showing it
/// twice. The other side of the same coin is the preamble a model writes before it calls a tool,
/// which was dropped entirely before and is the reason for this whole change.<br/><br/>
/// The adapter is scripted rather than real: what a provider puts on the wire is checked in the
/// accumulator tests, while this is about the loop in between.
/// </remarks>
[TestFixture]
public sealed class ToolCallingLoopTests
{
    private const string PREAMBLE = "Let me look that up.";
    private const string ANSWER = "Here is the answer.";
    private const string SEPARATOR = "\n\n";
    private const string NO_ANSWER = "did not return a final answer";
    private const string NO_USABLE_ANSWER = "did not return a usable answer";
    private const string EXPLANATION = "This request was declined.";
    
    [Test]
    public async Task APreambleReachesTheUserAlthoughItsRoundOnlyCalledATool()
    {
        //
        // The regression this whole change is about: a model which says what it is about to do
        // before it does it. That sentence never left the provider layer.
        //
        var adapter = new ScriptedAdapter(
            [Text(PREAMBLE), Completed(PREAMBLE, [Call("call-1")])],
            [Text(ANSWER), Completed(ANSWER)]);

        var written = await Run(adapter);
        
        Assert.That(written, Does.StartWith(PREAMBLE), "What the model says before it calls a tool is the first thing the user reads, not something we keep to ourselves.");
    }
    
    [Test]
    public async Task EveryTextIsWrittenExactlyOnce()
    {
        //
        // The one way this can go wrong: the round reports the same text its deltas already
        // carried, and the answer ends up on screen twice.
        //
        var adapter = new ScriptedAdapter(
            [Text(PREAMBLE), Completed(PREAMBLE, [Call("call-1")])],
            [Text(ANSWER), Completed(ANSWER)]);

        var written = await Run(adapter);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Occurrences(written, PREAMBLE), Is.EqualTo(1), "The preamble streamed out; the round reporting it again must not put it on screen a second time.");
            Assert.That(Occurrences(written, ANSWER), Is.EqualTo(1), "The same goes for the final answer, which is where a duplicate would be most visible.");
        }
    }
    
    [Test]
    public async Task OnlyARoundWhichSpeaksGetsASeparator()
    {
        //
        // A round which does nothing but call a tool must not leave a gap behind: the separator
        // belongs between two texts, not after every round.
        //
        var afterSpeaking = await Run(new ScriptedAdapter(
            [Text(PREAMBLE), Completed(PREAMBLE, [Call("call-1")])],
            [Text(ANSWER), Completed(ANSWER)]));

        var afterSilence = await Run(new ScriptedAdapter(
            [Completed(string.Empty, [Call("call-1")])],
            [Text(ANSWER), Completed(ANSWER)]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterSpeaking, Is.EqualTo($"{PREAMBLE}{SEPARATOR}{ANSWER}"), "Two texts from two rounds are two paragraphs, not one run-on sentence.");
            Assert.That(afterSilence, Is.EqualTo(ANSWER), "Nothing was said before, so there is nothing to separate from.");
        }
    }
    
    [Test]
    public async Task TheLimitMessageOnlyAppearsWhenTheLastRoundSaidNothing()
    {
        //
        // Reaching the limit means the model is asked for a final answer without tools. When it
        // gives one, that answer has already streamed out -- and the message about not having
        // answered has to stay away.
        //
        var answering = await Run(new ScriptedAdapter([..ExhaustTheToolBudget(), [Text(ANSWER), Completed(ANSWER)]]));
        var silent = await Run(new ScriptedAdapter([..ExhaustTheToolBudget(), [Completed(string.Empty)]]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answering, Does.EndWith(ANSWER).And.Not.Contains(NO_ANSWER), "The model answered, so nothing has to be said on its behalf.");
            Assert.That(silent, Does.Contain(NO_ANSWER), "It stayed silent after using up its tools, and silence would look like a hung request.");
        }
    }
    
    [Test]
    public async Task TheNoAnswerMessageOnlyAppearsWhenTheRoundSaidNothing()
    {
        var answering = await Run(new ScriptedAdapter(
            [Completed(string.Empty, [Call("call-1")])],
            [Text(ANSWER), Completed(ANSWER)]));

        var silent = await Run(new ScriptedAdapter(
            [Completed(string.Empty, [Call("call-1")])],
            [Completed(string.Empty)]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answering, Is.EqualTo(ANSWER), "There is an answer, so the fallback message has no place here.");
            Assert.That(silent, Does.Contain(NO_ANSWER), "The tool ran and nothing came of it, which the user has to be told.");
        }
    }
    
    [Test]
    public async Task OnlyANoticeInPlaceOfTheAnswerIsMarkedAsOne()
    {
        //
        // An agent which stores the answer as a result has to tell the notice apart from a word of the model, without
        // reading the text, which a language plugin translates:
        //
        var silentAfterLimit = await Collect(new ScriptedAdapter([..ExhaustTheToolBudget(), [Completed(string.Empty)]]));
        var silentAfterCall = await Collect(new ScriptedAdapter(
            [Completed(string.Empty, [Call("call-1")])],
            [Completed(string.Empty)]));

        var answering = await Collect(new ScriptedAdapter(
            [Completed(string.Empty, [Call("call-1")])],
            [Text(ANSWER), Completed(ANSWER)]));

        var answeringAfterLimit = await Collect(new ScriptedAdapter([..ExhaustTheToolBudget(), [Text(ANSWER), Completed(ANSWER)]]));
        var neverCompleting = await Collect(new ScriptedAdapter([Text(PREAMBLE)]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(silentAfterLimit.Where(chunk => chunk.EndsWithoutAnswer).Select(chunk => chunk.Content), Has.One.Contains(NO_ANSWER), "Silence after the last tools is a notice, and it carries the mark.");
            Assert.That(silentAfterCall.Where(chunk => chunk.EndsWithoutAnswer).Select(chunk => chunk.Content), Has.One.Contains(NO_ANSWER), "Silence after a tool call is a notice as well.");
            Assert.That(answering.Select(chunk => chunk.EndsWithoutAnswer), Is.All.False, "The model answered, so nothing is a notice.");
            Assert.That(answeringAfterLimit.Select(chunk => chunk.EndsWithoutAnswer), Is.All.False, "An answer after the limit is an answer.");
            Assert.That(neverCompleting.Select(chunk => chunk.EndsWithoutAnswer), Is.All.False, "A failed round was reported by its adapter, and the loop adds no notice of its own.");
        }
    }

    [Test]
    public async Task TheSourcesArriveAlthoughTheFinalTextNoLongerDoes()
    {
        //
        // The last round hands over an empty chunk carrying the sources, because its text went
        // out as deltas. Forget that chunk and the citation links of a web search disappear.
        //
        var source = new Source("Example", "https://example.org/", SourceOrigin.LLM);
        var adapter = new ScriptedAdapter(
            [Completed(string.Empty, [Call("call-1")], [source])],
            [Text(ANSWER), Completed(ANSWER)]);

        var chunks = await Collect(adapter);
        
        Assert.That(chunks.SelectMany(chunk => chunk.Sources).Select(x => x.URL), Does.Contain("https://example.org/"), "The sources of a round reach the caller even when its text does not.");
    }
    
    [Test]
    public async Task ARoundWhichNeverCompletesEndsQuietly()
    {
        //
        // A stream cut off mid-sentence, or a request which failed: the adapter has told the user
        // what went wrong already, so the loop adds nothing of its own.
        //
        var adapter = new ScriptedAdapter([Text(PREAMBLE)]);

        var chunks = await Collect(adapter);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(string.Concat(chunks.Select(x => x.Content)), Is.EqualTo(PREAMBLE), "What was streamed stays; nothing is taken back.");
            Assert.That(chunks.Select(x => x.Content), Has.None.Contains(NO_ANSWER), "An error message on top of the adapter's own would say the same thing twice.");
        }
    }
    
    [Test]
    public async Task ACallWithoutAnIdEndsTheConversation()
    {
        //
        // The result is correlated by that ID. Inventing one has the next request rejected, so
        // there is nothing to salvage from a round like this.
        //
        var written = await Run(new ScriptedAdapter(
            [Completed(string.Empty, [Call(string.Empty)])],
            [Text(ANSWER), Completed(ANSWER)]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(written, Does.Contain("The tool call was invalid."), "The user learns why the answer stops here.");
            Assert.That(written, Does.Not.Contain(ANSWER), "And the loop does not carry on into a round the provider would refuse.");
        }
    }
    
    [Test]
    public async Task TheModelsTurnIsRecordedOncePerRoundAndBeforeItsResults()
    {
        //
        // The provider has to know about the turn before it is sent results for it, and recording
        // it twice would send the same tool call twice.
        //
        var adapter = new ScriptedAdapter(
            [Text(PREAMBLE), Completed(PREAMBLE, [Call("call-1"), Call("call-2")])],
            [Text(ANSWER), Completed(ANSWER)]);

        await Run(adapter);
        
        Assert.That(adapter.Recordings, Is.EqualTo(new[] { "turn", "result:call-1", "result:call-2" }), "One turn, then its results, in the order the model asked for them.");
    }
    
    [Test]
    public async Task ACancelledStreamStopsTheLoopWhereItIs()
    {
        //
        // What the user sees when they press stop. The provider's stream reader ends quietly on
        // a cancellation rather than throwing, so the round reaches its end without completing --
        // which has to leave the text alone and add nothing to it.
        //
        using var cancellation = new CancellationTokenSource();
        var adapter = new ScriptedAdapter([Text(PREAMBLE), Text(ANSWER), Completed(ANSWER)])
        {
            CancelAfterFirstEvent = cancellation,
        };

        var chunks = await Collect(adapter, cancellation.Token);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(string.Concat(chunks.Select(x => x.Content)), Is.EqualTo(PREAMBLE), "Everything written before the stop stays, and nothing after it arrives.");
            Assert.That(chunks.Select(x => x.Content), Has.None.Contains(NO_ANSWER), "A stop is not a failure to answer, so it is not reported as one.");
        }
    }

    [Test]
    public async Task AStopRightAfterASilentRoundIsNotReportedAsAnInvalidAnswer()
    {
        //
        // The user stops the answer just after the provider closed the stream of a round which
        // said nothing and called nothing, e.g., of a reasoning model which never got to its first
        // word. That is no invalid answer of the provider, and reporting it as one would put an
        // error message on top of the stop.
        //
        using var cancellation = new CancellationTokenSource();
        var adapter = new ScriptedAdapter([Completed(string.Empty)])
        {
            CancelAfterFirstEvent = cancellation,
        };

        var chunks = await Collect(adapter, cancellation.Token);

        Assert.That(string.Concat(chunks.Select(x => x.Content)), Is.Empty, "A stop is neither an error nor an answer, so nothing is written on its behalf.");
    }

    [Test]
    public async Task AToolCallWhichArrivedBeforeTheStopDoesNotRun()
    {
        //
        // The model asked for a tool, and the user stopped the answer before the tool ran. Running
        // it anyway would act on behalf of an answer nobody waits for any longer, e.g., search the
        // web with the question of the chat, and then ask the model for a round of its own.
        //
        using var cancellation = new CancellationTokenSource();
        var adapter = new ScriptedAdapter(
            [Completed(string.Empty, [Call("call-1")])],
            [Text(ANSWER), Completed(ANSWER)])
        {
            CancelAfterFirstEvent = cancellation,
        };

        var written = string.Concat((await Collect(adapter, cancellation.Token)).Select(x => x.Content));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(adapter.Recordings, Is.Empty, "Nothing is recorded and nothing is run once the user said stop.");
            Assert.That(adapter.RequestedRounds, Is.EqualTo(1), "No further round is asked for.");
            Assert.That(written, Is.Empty, "And nothing is written on behalf of the stop.");
        }
    }

    [Test]
    public async Task OnlyTheFirstRoundsUsageReachesTheAnswer()
    {
        //
        // Every round is a request of its own, and every one of them reports what it cost. Only
        // the first one describes what the next question will be sent after: every later round
        // carries the tool calls and their results on top, none of which is sent again once the
        // answer stands.
        //
        var adapter = new ScriptedAdapter(
            [Usage(1200), Completed(string.Empty, [Call("call-1")])],
            [Text(ANSWER), Usage(9800), Completed(ANSWER)]);

        var usages = (await Collect(adapter)).Where(chunk => chunk.Usage.IsKnown).Select(chunk => chunk.Usage.PromptTokens);

        Assert.That(usages, Is.EqualTo(new[] { 1200 }), "The second round's prompt holds the tool result as well, which the next question is not sent with.");
    }

    [Test]
    public async Task ALaterRoundsUsageLeavesItsTextAndNothingElse()
    {
        //
        // Some providers send the usage next to the last piece of text rather than on a line of
        // its own. Dropping the usage must not drop that text, and a delta which carried nothing
        // but the usage must not turn into an empty chunk of its own.
        //
        var withUsage = await Collect(new ScriptedAdapter(
            [Completed(string.Empty, [Call("call-1")])],
            [Usage(9800), Usage(9800, ANSWER), Completed(ANSWER)]));

        var withoutUsage = await Collect(new ScriptedAdapter(
            [Completed(string.Empty, [Call("call-1")])],
            [Text(ANSWER), Completed(ANSWER)]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withUsage.Select(x => x.Content), Is.EqualTo(withoutUsage.Select(x => x.Content)), "The same chunks arrive as if the round had reported nothing.");
            Assert.That(withUsage.Select(x => x.Usage.IsKnown), Has.None.True, "And none of them carries the usage on.");
        }
    }

    [Test]
    public async Task ThinkingInALaterRoundNeverReachesTheText()
    {
        //
        // A server which leaves the thinking of a model in its answer does so in every round. Only the first round
        // used to stand at the beginning of the text, where the chat looked for thinking.
        //
        const string FIRST = "[THINK]I should look this up.[/THINK]";
        const string SECOND = "[THINK]Now I know.[/THINK]\n\n";
        var chunks = await Collect(new ScriptedAdapter(
            [Text(FIRST), Completed(FIRST, [Call("call-1")])],
            [Text(SECOND), Text(ANSWER), Completed(SECOND + ANSWER)]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(string.Concat(chunks.Select(chunk => chunk.Content)), Is.EqualTo(ANSWER), "Neither round shows its thinking, and a round which only thought gets no separator.");
            Assert.That(chunks.Where(chunk => chunk.IsReasoning).Select(chunk => chunk.Content), Is.EqualTo(new[] { string.Empty, string.Empty }), "Each round tells the user that the model is thinking.");
        }
    }

    [Test]
    public async Task ThinkingAfterAPreambleGetsNoSeparatorOfItsOwn()
    {
        const string THINKING = "<think>Now I know.</think>";
        var written = await Run(new ScriptedAdapter(
            [Text(PREAMBLE), Completed(PREAMBLE, [Call("call-1")])],
            [Text(THINKING), Text(ANSWER), Completed(THINKING + ANSWER)]));

        Assert.That(written, Is.EqualTo($"{PREAMBLE}{SEPARATOR}{ANSWER}"), "The separator goes out once, in front of the answer, not in front of the thinking.");
    }

    [Test]
    public async Task ARoundWhichOnlyThoughtGaveNoAnswer()
    {
        const string THINKING = "[THINK]Nothing came of it.[/THINK]";
        var written = await Run(new ScriptedAdapter(
            [Completed(string.Empty, [Call("call-1")])],
            [Text(THINKING), Completed(THINKING)]));

        Assert.That(written, Does.Contain(NO_ANSWER), "Thinking is no answer, so the user has to be told that none came.");
    }

    [Test]
    public async Task ADiscardedRoundIsRequestedOnceMore()
    {
        //
        // The provider let the model write and then called all of it unusable. The user reads the answer of the second
        // attempt, as if the first one had never been there.
        //
        var adapter = new ScriptedAdapter(
            [Text(PREAMBLE), Discarded()],
            [Text(ANSWER), Completed(ANSWER)]);

        var chunks = await Collect(adapter);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chunks.Select(chunk => chunk.Content), Does.Contain(PREAMBLE), "The text went out while the model wrote it, so there is something to take back.");
            Assert.That(ShownText(chunks), Is.EqualTo(ANSWER), "What the provider called unusable is gone, and the answer starts without a separator.");
            Assert.That(chunks.Select(chunk => chunk.EndsWithoutAnswer), Is.All.False, "The model answered after all.");
            Assert.That(adapter.RequestedRounds, Is.EqualTo(2));
            Assert.That(adapter.Recordings, Is.Empty, "Nothing of the discarded round goes back to the model.");
        }
    }

    [Test]
    public async Task OnlyTheTextOfTheDiscardedRoundIsTakenBack()
    {
        //
        // The text of the rounds before stays, and the separator which the discarded round brought goes with it.
        // Otherwise, the answer would follow after two of them.
        //
        const string UNUSABLE = "Let me calculate that.";
        var adapter = new ScriptedAdapter(
            [Text(PREAMBLE), Completed(PREAMBLE, [Call("call-1")])],
            [Text("Let me "), Text("calculate that."), Discarded()],
            [Text(ANSWER), Completed(ANSWER)]);

        var chunks = await Collect(adapter);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShownText(chunks), Is.EqualTo($"{PREAMBLE}{SEPARATOR}{ANSWER}"), "The preamble stays, and one separator stands between the two texts.");
            Assert.That(chunks.Sum(chunk => chunk.CharactersTakenBack), Is.EqualTo(SEPARATOR.Length + UNUSABLE.Length), "Exactly the text of the discarded round and its separator go.");
            Assert.That(adapter.Recordings, Is.EqualTo(new[] { "turn", "result:call-1" }), "The model's turn and its result are those of the first round alone.");
        }
    }

    [Test]
    public async Task ADiscardedRoundWithoutTextTakesNothingBack()
    {
        //
        // A thinking block or a tool call shows no text, and what the separator still holds back never went out:
        //
        var silent = await Collect(new ScriptedAdapter(
            [Discarded()],
            [Text(ANSWER), Completed(ANSWER)]));

        var heldBack = await Collect(new ScriptedAdapter(
            [Text("<thi"), Discarded()],
            [Text(ANSWER), Completed(ANSWER)]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(silent.Select(chunk => chunk.CharactersTakenBack), Is.All.Zero, "There was nothing to read, so there is nothing to take back.");
            Assert.That(ShownText(silent), Is.EqualTo(ANSWER));
            Assert.That(heldBack.Select(chunk => chunk.CharactersTakenBack), Is.All.Zero);
            Assert.That(ShownText(heldBack), Is.EqualTo(ANSWER), "What waited for the next chunk belongs to the discarded round and goes with it.");
        }
    }

    [Test]
    public async Task ARoundDiscardedTwiceEndsWithOneNotice()
    {
        //
        // Asking again and again would cost the user money for nothing. They have to read what happened, though, since
        // no error message was shown, and the sources of the rounds before stay with the answer.
        //
        var source = new Source("Example", "https://example.org/", SourceOrigin.LLM);
        var adapter = new ScriptedAdapter(
            [Text(PREAMBLE), Completed(PREAMBLE, [Call("call-1")], [source])],
            [Text("Let me calculate that."), Discarded()],
            [Text("Let me try again."), Discarded()],
            [Text(ANSWER), Completed(ANSWER)]);

        var chunks = await Collect(adapter);
        var notices = chunks.Where(chunk => chunk.EndsWithoutAnswer).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(adapter.RequestedRounds, Is.EqualTo(3), "The round is requested twice, and then never again.");
            Assert.That(notices.Select(chunk => chunk.Content), Has.One.Contains(NO_USABLE_ANSWER), "One notice, marked as such.");
            Assert.That(notices.SelectMany(chunk => chunk.Sources).Select(x => x.URL), Does.Contain("https://example.org/"), "What the tools contributed goes out with the last chunk, as always.");
            Assert.That(ShownText(chunks), Does.StartWith($"{PREAMBLE}{SEPARATOR}").And.Contains(NO_USABLE_ANSWER), "The text of the round before stays, and the notice is a paragraph of its own.");
            Assert.That(ShownText(chunks), Does.Not.Contain("Let me calculate that.").And.Not.Contains("Let me try again."), "Neither attempt leaves anything behind.");
        }
    }

    [Test]
    public async Task EveryRoundGetsItsSecondAttempt()
    {
        //
        // A long conversation may meet the same trouble more than once, each time in another round:
        //
        var adapter = new ScriptedAdapter(
            [Discarded()],
            [Completed(string.Empty, [Call("call-1")])],
            [Discarded()],
            [Text(ANSWER), Completed(ANSWER)]);

        var chunks = await Collect(adapter);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShownText(chunks), Is.EqualTo(ANSWER));
            Assert.That(adapter.RequestedRounds, Is.EqualTo(4));
        }
    }

    [Test]
    public async Task TheRoundAfterTheLimitGetsASecondAttemptAsWell()
    {
        var adapter = new ScriptedAdapter([..ExhaustTheToolBudget(), [Text(PREAMBLE), Discarded()], [Text(ANSWER), Completed(ANSWER)]]);
        var chunks = await Collect(adapter);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShownText(chunks), Is.EqualTo(ANSWER), "The model answered on the second attempt, so nothing has to be said on its behalf.");
            Assert.That(adapter.RequestedRounds, Is.EqualTo(ToolSelectionRules.MAX_TOOL_CALLS + 2));
        }
    }

    [Test]
    public async Task AStopAfterADiscardedRoundRequestsNothingMore()
    {
        using var cancellation = new CancellationTokenSource();
        var adapter = new ScriptedAdapter(
            [Discarded()],
            [Text(ANSWER), Completed(ANSWER)])
        {
            CancelAfterFirstEvent = cancellation,
        };

        var chunks = await Collect(adapter, cancellation.Token);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(adapter.RequestedRounds, Is.EqualTo(1), "Nobody waits for a second attempt any longer, and it would cost money.");
            Assert.That(ShownText(chunks), Is.Empty, "A stop is no failure of the model, so no notice says so.");
        }
    }

    [Test]
    public async Task TheFirstAttemptReportsTheUsageOfTheFirstRound()
    {
        //
        // Both attempts send the same request, so the report of the first one describes the conversation, although its
        // answer is gone.
        //
        var adapter = new ScriptedAdapter(
            [Usage(1200), Discarded()],
            [Text(ANSWER), Usage(1200), Completed(ANSWER)]);

        var usages = (await Collect(adapter)).Where(chunk => chunk.Usage.IsKnown).Select(chunk => chunk.Usage.PromptTokens);

        Assert.That(usages, Is.EqualTo(new[] { 1200 }));
    }

    [Test]
    public async Task NoToolRunsFromAnAnswerWhichEndedEarly([Values] EarlyAnswerEndReason reason)
    {
        //
        // The call reads like a complete one, and it may even be one. Still, the model was not done, so nobody knows
        // whether it is what the model wanted to send:
        //
        var adapter = new ScriptedAdapter(
            [Text(PREAMBLE), EndedEarly(reason, PREAMBLE, [Call("call-1")])],
            [Text(ANSWER), Completed(ANSWER)]);

        var chunks = await Collect(adapter);
        var answer = Shown(chunks);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(adapter.Recordings, Is.Empty, "The call neither runs nor goes back to the model.");
            Assert.That(adapter.RequestedRounds, Is.EqualTo(1), "The same request would end the same way, and cost money again.");
            Assert.That(answer.EarlyEnd?.Reason, Is.EqualTo(reason));
            Assert.That(answer.EarlyEnd?.LeftOutToolCalls, Is.True, "The user learns that the tools did not run.");
            Assert.That(chunks.Select(chunk => chunk.EarlyEnd).Count(earlyEnd => earlyEnd is not null), Is.EqualTo(1));
        }
    }

    [TestCase(EarlyAnswerEndReason.OUTPUT_LIMIT)]
    [TestCase(EarlyAnswerEndReason.CONTEXT_WINDOW)]
    [TestCase(EarlyAnswerEndReason.CONTENT_FILTER)]
    [TestCase(EarlyAnswerEndReason.OTHER)]
    public async Task TheTextOfAnIncompleteAnswerStays(EarlyAnswerEndReason reason)
    {
        // The text ends with what might have become a marker, so the separator holds it back until the end:
        var answer = Shown(await Collect(new ScriptedAdapter([Text("The first half, 1 <"), EndedEarly(reason, "The first half, 1 <")])));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Text, Is.EqualTo("The first half, 1 <"));
            Assert.That(answer.EarlyEnd?.LeftOutToolCalls, Is.False);
            Assert.That(answer.EndedWithoutAnswer, Is.False, "A part of the answer is there.");
        }
    }

    [Test]
    public async Task ARefusalTakesBackTheTextOfItsRoundOnly()
    {
        //
        // The text of the rounds before stays, together with what the tools contributed. That of the declined round
        // goes with its separator, also what was held back until the end:
        //
        var source = new Source("Example", "https://example.org/", SourceOrigin.LLM);
        var sourceOfRefusal = new Source("Declined", "https://example.com/", SourceOrigin.LLM);
        var adapter = new ScriptedAdapter(
            [Text(PREAMBLE), Completed(PREAMBLE, [Call("call-1")], [source])],
            [Text("Sure, "), Text("first you <"), EndedEarly(EarlyAnswerEndReason.REFUSAL, "Sure, first you <", sources: [sourceOfRefusal])],
            [Text(ANSWER), Completed(ANSWER)]);

        var answer = Shown(await Collect(adapter));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Text, Is.EqualTo(PREAMBLE));
            Assert.That(answer.EndedWithoutAnswer, Is.True, "What is left was written before the tools ran.");
            Assert.That(answer.EarlyEnd?.Explanation, Is.EqualTo(EXPLANATION));
            Assert.That(answer.Sources.Select(x => x.URL), Is.EqualTo(new[] { "https://example.org/" }), "A source of the declined text would back up nothing.");
            Assert.That(adapter.RequestedRounds, Is.EqualTo(2), "The model would decline again.");
        }
    }

    [Test]
    public async Task AnAnswerWhichEndedBeforeItsFirstWordIsNoInvalidResponse([Values] EarlyAnswerEndReason reason, [Values] bool afterTheLimit)
    {
        //
        // For example, a model which thought until it reached the maximum length. The user reads the reason instead of
        // an error message about the configuration of the provider, or of a notice about the tools:
        //
        IReadOnlyList<ToolCallingStreamEvent> lastRound = [EndedEarly(reason, string.Empty)];
        var chunks = await Collect(new ScriptedAdapter(afterTheLimit ? [..ExhaustTheToolBudget(), lastRound] : [lastRound]));
        var answer = Shown(chunks);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Text, Is.Empty);
            Assert.That(answer.EarlyEnd?.Reason, Is.EqualTo(reason));
            Assert.That(answer.EndedWithoutAnswer, Is.True);
        }
    }

    [Test]
    public async Task AStopComesBeforeAnEarlyEnd()
    {
        using var cancellation = new CancellationTokenSource();
        var adapter = new ScriptedAdapter([EndedEarly(EarlyAnswerEndReason.REFUSAL, string.Empty, [Call("call-1")])])
        {
            CancelAfterFirstEvent = cancellation,
        };

        var chunks = await Collect(adapter, cancellation.Token);

        Assert.That(chunks.Select(chunk => chunk.EarlyEnd), Is.All.Null, "The user ended the answer, and nobody else.");
    }

    [Test]
    public async Task TheLogNamesTheReasonButNotTheExplanation()
    {
        var log = new LogRecorder();
        await Collect(new ScriptedAdapter([EndedEarly(EarlyAnswerEndReason.REFUSAL, string.Empty, [Call("call-1")])]), log: log);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(log.Warnings, Has.Count.EqualTo(1));
            Assert.That(log.Warnings[0], Does.Contain("synthetic_reason").And.Contains("LeftOutToolCalls=1").And.Contains("Test provider").And.Contains("test-model"));
            Assert.That(log.Warnings[0], Does.Not.Contain(EXPLANATION), "An explanation may quote what the user wrote.");
        }
    }

    /// <summary>
    /// The answer in the end: the chunks applied to it, the way the chat does it.
    /// </summary>
    private static ContentText Shown(IEnumerable<ContentStreamChunk> chunks)
    {
        var answer = new ContentText { InitialRemoteWait = true };
        foreach (var chunk in chunks)
            answer.ApplyStreamChunk(chunk, "test-model", 1);

        return answer;
    }

    /// <summary>
    /// What the user reads in the end.
    /// </summary>
    private static string ShownText(IEnumerable<ContentStreamChunk> chunks) => Shown(chunks).Text;

    /// <summary>
    /// As many rounds calling one tool each as it takes to use up the tool budget.
    /// </summary>
    private static List<IReadOnlyList<ToolCallingStreamEvent>> ExhaustTheToolBudget() => Enumerable
        .Range(0, ToolSelectionRules.MAX_TOOL_CALLS)
        .Select(IReadOnlyList<ToolCallingStreamEvent> (round) => [Completed(string.Empty, [Call($"call-{round}")])])
        .ToList();
    
    private static ToolCallingStreamEvent Text(string text) => ToolCallingStreamEvent.TextDelta(text);

    private static ToolCallingStreamEvent Usage(int promptTokens, string text = "") => ToolCallingStreamEvent.TextDelta(new ContentStreamChunk(text, [], TokenUsage.Of(promptTokens)));

    private static ToolCallingStreamEvent Completed(string text, IReadOnlyList<ToolCallingRequestedCall>? calls = null, IReadOnlyList<ISource>? sources = null)
        => ToolCallingStreamEvent.RoundCompleted(new ToolCallingRound(text, calls ?? [], sources ?? []));
    
    private static ToolCallingStreamEvent EndedEarly(EarlyAnswerEndReason reason, string text, IReadOnlyList<ToolCallingRequestedCall>? calls = null, IReadOnlyList<ISource>? sources = null)
        => ToolCallingStreamEvent.RoundCompleted(new ToolCallingRound(text, calls ?? [], sources ?? []) { EarlyEnd = EarlyAnswerEnd.Of(reason, "synthetic_reason", EXPLANATION) });

    private static ToolCallingStreamEvent Discarded() => ToolCallingStreamEvent.RoundDiscarded("synthetic_reason");

    private static ToolCallingRequestedCall Call(string callId) => new(callId, "some_tool", "{}", true);
    
    private static async Task<string> Run(ScriptedAdapter adapter) => string.Concat((await Collect(adapter)).Select(chunk => chunk.Content));
    
    private static async Task<List<ContentStreamChunk>> Collect(ScriptedAdapter adapter, CancellationToken token = default, ILogger<ToolCallingLoop>? log = null)
    {
        var loop = new ToolCallingLoop(log ?? NullLogger<ToolCallingLoop>.Instance);
        var chunks = new List<ContentStreamChunk>();
        await foreach (var chunk in loop.RunAsync(adapter, CreateContext(), token))
            chunks.Add(chunk);

        return chunks;
    }
    
    /// <summary>
    /// A context which needs nothing of the application around it.
    /// </summary>
    /// <remarks>
    /// Without an assistant message, every UI call of the context returns right away, which is
    /// what keeps the service provider out of these tests. The tool executor gets neither a
    /// settings service, a registry, nor a prompt injection filter for the same reason: with no
    /// runnable tools, every call ends as blocked long before any setting is read or any result filtered.
    /// </remarks>
    private static ToolCallingLoopContext CreateContext() => new()
    {
        ChatThread = new(),
        Offer = ToolOffer.EMPTY,
        ToolExecutor = new(null!, null!, null!, NullLogger<ToolExecutor>.Instance),
        Provider = new NoProvider(),
        CurrentAssistantContent = null,
        ProviderInstanceName = "Test provider",
        ProviderType = LLMProviders.NONE,
        ModelId = "test-model",
    };
    
    private static int Occurrences(string text, string part)
    {
        var count = 0;
        for (var index = text.IndexOf(part, StringComparison.Ordinal); index >= 0; index = text.IndexOf(part, index + part.Length, StringComparison.Ordinal))
            count++;

        return count;
    }
    
    /// <summary>
    /// An adapter which plays back a script of events, one list per round.
    /// </summary>
    private sealed class ScriptedAdapter(params IReadOnlyList<ToolCallingStreamEvent>[] rounds) : IToolCallingProviderAdapter
    {
        private readonly Queue<IReadOnlyList<ToolCallingStreamEvent>> remainingRounds = new(rounds);
        
        /// <summary>
        /// When set, the run is cancelled right after the first event of the first round, the way
        /// a user pressing stop cancels one.
        /// </summary>
        public CancellationTokenSource? CancelAfterFirstEvent { get; init; }
        
        /// <summary>
        /// What the loop recorded, in the order it did.
        /// </summary>
        public List<string> Recordings { get; } = [];

        /// <summary>
        /// How many rounds the loop asked for.
        /// </summary>
        public int RequestedRounds { get; private set; }

        /// <inheritdoc />
        public IReadOnlyList<string> RecordedRequestTexts => [];

        /// <inheritdoc />
        public async IAsyncEnumerable<ToolCallingStreamEvent> ExecuteRoundAsync(string? finalResponseInstruction, bool mayCallTools, [EnumeratorCancellation] CancellationToken token = default)
        {
            this.RequestedRounds++;
            await Task.Yield();
            if (this.remainingRounds.Count is 0)
                yield break;

            foreach (var streamEvent in this.remainingRounds.Dequeue())
            {
                //
                // Ending rather than throwing, which is what the shared stream reader does when a
                // cancellation reaches it: it stops reading lines and lets the round end without
                // its completed event.
                //
                if (token.IsCancellationRequested)
                    yield break;

                yield return streamEvent;
                this.CancelAfterFirstEvent?.Cancel();
            }
        }
        
        /// <inheritdoc />
        public void RecordAssistantTurn() => this.Recordings.Add("turn");
        
        /// <inheritdoc />
        public void RecordToolResult(string callId, string content, bool isError = false) => this.Recordings.Add($"result:{callId}");

        public void RecordLoadedTools(string callId, string content, IReadOnlyList<RunnableTool> loadedTools) => this.Recordings.Add($"loaded:{callId}");
    }

    /// <summary>
    /// Keeps the warnings of the loop.
    /// </summary>
    private sealed class LogRecorder : ILogger<ToolCallingLoop>
    {
        /// <summary>
        /// The warnings, in the order they arrived.
        /// </summary>
        public List<string> Warnings { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel is LogLevel.Warning)
                this.Warnings.Add(formatter(state, exception));
        }
    }
}