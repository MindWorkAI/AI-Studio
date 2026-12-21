using AIStudio.Provider;
using AIStudio.Tools;
using AIStudio.Provider.OpenAI;
using AIStudio.Tools.ToolCallingSystem.Harness;

namespace AIStudio.Tests.Provider.ToolCalling;

/// <summary>
/// Checks how a streamed Chat Completions answer is put back together.
/// </summary>
/// <remarks>
/// Seventeen providers share this one path, and they disagree on nearly every detail of it: some
/// send the index with every fragment, some only with the first, some send no index at all, and
/// not all of them close the stream with a "[DONE]". Each of those is one case below, because
/// each of them is one provider whose tool calls would otherwise fall apart.
/// </remarks>
[TestFixture]
public sealed class ChatCompletionToolCallAccumulatorTests
{
    [Test]
    public void ArgumentsSpreadOverManyFragmentsBecomeOneCall()
    {
        var message = Read(
            """{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"id":"call_1","type":"function","function":{"name":"web_search","arguments":"{\"qu"}}]}}]}""",
            """{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"function":{"arguments":"ery\":"}}]}}]}""",
            """{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"function":{"arguments":"\"wea"}}]}}]}""",
            """{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"function":{"arguments":"ther\""}}]}}]}""",
            """{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"function":{"arguments":"}"}}]}}]}""",
            "[DONE]");

        var call = message!.ToolCalls!.Single()!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(call.Id, Is.EqualTo("call_1"), "The ID arrived with the first fragment and belongs to the whole call.");
            Assert.That(call.Function!.Name, Is.EqualTo("web_search"), "So does the name.");
            Assert.That(call.Function!.Arguments, Is.EqualTo("""{"query":"weather"}"""), "And the arguments are the fragments in the order they came, joined without anything in between.");
        }
    }
    
    [Test]
    public void TwoCallsWrittenAtTheSameTimeStayApart()
    {
        //
        // Nothing says a model finishes one call before it starts the next, and the index is
        // what keeps the fragments of the two from running into each other.
        //
        var message = Read(
            """{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"id":"call_a","function":{"name":"web_search","arguments":"{\"query\":"}}]}}]}""",
            """{"choices":[{"index":0,"delta":{"tool_calls":[{"index":1,"id":"call_b","function":{"name":"read_web_page","arguments":"{\"url\":"}}]}}]}""",
            """{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"function":{"arguments":"\"a\"}"}}]}}]}""",
            """{"choices":[{"index":0,"delta":{"tool_calls":[{"index":1,"function":{"arguments":"\"b\"}"}}]}}]}""");

        Assert.That(message!.ToolCalls!.Select(x => $"{x!.Id}:{x.Function!.Arguments}"), Is.EqualTo(new[]
        {
            """call_a:{"query":"a"}""",
            """call_b:{"url":"b"}""",
        }), "Each call collects its own fragments, whichever order they arrive in.");
    }
    
    [Test]
    public void AProviderWhichSendsNoIndexStillGetsAWholeCall()
    {
        //
        // Some gateways leave the index out once the call is open. What is left to correlate by
        // is the ID, and after that the call which was opened last.
        //
        var message = Read(
            """{"choices":[{"index":0,"delta":{"tool_calls":[{"id":"call_1","function":{"name":"web_search","arguments":"{\"query\":"}}]}}]}""",
            """{"choices":[{"index":0,"delta":{"tool_calls":[{"function":{"arguments":"\"weather\"}"}}]}}]}""");

        var call = message!.ToolCalls!.Single()!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(call.Id, Is.EqualTo("call_1"), "One call, not two: a fragment without an index belongs to the one being written.");
            Assert.That(call.Function!.Arguments, Is.EqualTo("""{"query":"weather"}"""), "And its arguments are complete.");
        }
    }
    
    [Test]
    public void AWholeCallInOneFragmentWorksJustAsWell()
    {
        var message = Read("""{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"id":"call_1","type":"function","function":{"name":"web_search","arguments":"{\"query\":\"weather\"}"}}]},"finish_reason":"tool_calls"}]}""");

        var call = message!.ToolCalls!.Single()!;
        Assert.That(call.Function!.Arguments, Is.EqualTo("""{"query":"weather"}"""), "Fragmenting is what providers may do, not what they must do.");
    }
    
    [Test]
    public void TextAndAToolCallInTheSameRoundBothSurvive()
    {
        //
        // The preamble case on the wire: the model says what it is going to do and then does it.
        //
        var accumulator = new ChatCompletionToolCallAccumulator();
        var shown = string.Concat(Lines(
                """{"choices":[{"index":0,"delta":{"content":"Let me look "}}]}""",
                """{"choices":[{"index":0,"delta":{"content":"that up."}}]}""",
                """{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"id":"call_1","function":{"name":"web_search","arguments":"{}"}}]}}]}""")
            .Select(accumulator.Process)
            .Where(part => part.HasContent)
            .Select(part => part.TextDelta));

        var message = accumulator.Build();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shown, Is.EqualTo("Let me look that up."), "The text goes out while it is being written, in the pieces it arrives in.");
            Assert.That(message!.Content, Is.EqualTo("Let me look that up."), "And the same text goes back to the provider as what the model said.");
            Assert.That(message.ToolCalls!.Single()!.Id, Is.EqualTo("call_1"), "The tool call of that round is there as well.");
        }
    }
    
    [Test]
    public void ContentSentAsPartsIsReadAsText()
    {
        // Some gateways send the content the way a request carries it, as a list of parts:
        var message = Read("""{"choices":[{"index":0,"delta":{"content":[{"type":"text","text":"Hello"}]}}]}""");

        Assert.That(message!.Content, Is.EqualTo("Hello"), "A provider which sends parts instead of a string is still sending text.");
    }
    
    [Test]
    public void ReasoningTravelsSeparatelyFromTheAnswer()
    {
        var message = Read(
            """{"choices":[{"index":0,"delta":{"reasoning_content":"Thinking about it."}}]}""",
            """{"choices":[{"index":0,"delta":{"content":"The answer."}}]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(message!.ReasoningContent, Is.EqualTo("Thinking about it."), "Reasoning is kept, because the next request is charged for it.");
            Assert.That(message.Content, Is.EqualTo("The answer."), "And it is not mixed into the answer.");
        }
    }

    [Test]
    public void ReasoningGoesOutApartFromTheText()
    {
        //
        // vLLM and DeepSeek name it reasoning_content, Ollama, OpenRouter, and Groq reasoning. Either
        // way it tells that the model thinks, apart from the answer, and goes back with the next round.
        //
        var accumulator = new ChatCompletionToolCallAccumulator();
        var parts = Lines(
                """{"choices":[{"index":0,"delta":{"reasoning_content":"Thinking "}}]}""",
                """{"choices":[{"index":0,"delta":{"reasoning":"further."}}]}""",
                """{"choices":[{"index":0,"delta":{"content":"The answer."}}]}""")
            .Select(accumulator.Process)
            .ToList();

        var message = accumulator.Build();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(parts.Take(2).All(part => part.IsReasoning), Is.True, "Each piece of reasoning tells the user why no text arrives yet, under either name.");
            Assert.That(parts.Take(2).Any(part => part.HasContent), Is.False, "Reasoning alone is no text of the answer.");
            Assert.That(parts[2].IsReasoning, Is.False, "Text is the answer, not reasoning.");
            Assert.That(message!.Content, Is.EqualTo("The answer."), "The answer holds its text alone.");
            Assert.That(message.ReasoningContent, Is.EqualTo("Thinking further."), "What goes back with the next round is all of the reasoning, under either name.");
        }
    }

    [Test]
    public void ReasoningUnderTheShorterNameTravelsSeparatelyAsWell()
    {
        //
        // Hetzner and OpenRouter, among others, send the reasoning as "reasoning". It is the same
        // reasoning, so it goes back the same way, as "reasoning_content".
        //
        var message = Read(
            """{"choices":[{"index":0,"delta":{"reasoning":"Thinking about it."}}]}""",
            """{"choices":[{"index":0,"delta":{"content":"The answer."}}]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(message!.ReasoningContent, Is.EqualTo("Thinking about it."));
            Assert.That(message.Content, Is.EqualTo("The answer."));
        }
    }

    [Test]
    public void ReasoningSentUnderBothNamesIsKeptOnce()
    {
        var message = Read("""{"choices":[{"index":0,"delta":{"reasoning_content":"Thinking about it.","reasoning":"Thinking about it."}}]}""");

        Assert.That(message!.ReasoningContent, Is.EqualTo("Thinking about it."), "A server which fills both fields says the same thing twice, not two things.");
    }

    [Test]
    public void ThinkingOfMistralSaysThatTheModelReasons()
    {
        var accumulator = new ChatCompletionToolCallAccumulator();
        var parts = Lines(
                """{"choices":[{"index":0,"delta":{"content":[{"type":"thinking","thinking":[{"type":"text","text":"Let me consider this."}]}]}}]}""",
                """{"choices":[{"index":0,"delta":{"content":[{"type":"text","text":"The answer."}]}}]}""")
            .Select(accumulator.Process)
            .ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parts[0].IsReasoning, Is.True, "Mistral's API sends the thinking as a part of the content, which tells the user why no text arrives yet.");
            Assert.That(parts[0].HasContent, Is.False, "The thinking itself still does not show.");
            Assert.That(parts[1].IsReasoning, Is.False, "Text is the answer, not reasoning.");
        }
    }

    [Test]
    public void ThinkingOfMistralStaysOutOfTheAnswer()
    {
        var message = Read(
            """{"choices":[{"index":0,"delta":{"content":[{"type":"thinking","thinking":[{"type":"text","text":"Let me consider this."}]}]}}]}""",
            """{"choices":[{"index":0,"delta":{"content":[{"type":"text","text":"The answer."}]}}]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(message!.Content, Is.EqualTo("The answer."), "The thinking is no part of what the model answered.");
            Assert.That(message.ReasoningContent, Is.Null, "Nor does it go back as reasoning, which Mistral's API never sends in a field of its own.");
        }
    }

    [Test]
    public void ReasoningWhichIsNoTextBreaksNothing()
    {
        var accumulator = new ChatCompletionToolCallAccumulator();
        var part = accumulator.Process(Event("""{"choices":[{"index":0,"delta":{"reasoning":{"summary":"Thinking about it."},"content":"The answer."}}]}"""));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(part.IsReasoning, Is.False, "Only text counts as reasoning.");
            Assert.That(part.HasContent, Is.True, "And the answer on the same line still arrives.");
        }
    }

    [Test]
    public void AToolWhichTakesNothingGetsAnEmptyObject()
    {
        //
        // A parameterless tool is called without a single argument fragment, while the very same
        // call carries an empty object when it is not streamed. Handing on the empty string here
        // would have every one of those calls rejected as invalid.
        //
        var withoutAnyFragment = Read("""{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"id":"call_1","function":{"name":"get_time"}}]}}]}""");
        var withAnEmptyFragment = Read("""{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"id":"call_1","function":{"name":"get_time","arguments":""}}]}}]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withoutAnyFragment!.ToolCalls!.Single()!.Function!.Arguments, Is.EqualTo("{}"), "No fragment at all is a call without arguments, not a broken one.");
            Assert.That(withAnEmptyFragment!.ToolCalls!.Single()!.Function!.Arguments, Is.EqualTo("{}"), "And neither is the empty fragment some providers send instead.");
        }
    }
    
    [Test]
    public void ARoundWithoutTextHasNoContentAtAll()
    {
        //
        // An empty string in place of the missing content is rejected by some providers, so the
        // field has to be absent exactly as it is in a non-streamed answer.
        //
        var message = Read("""{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"id":"call_1","function":{"name":"web_search","arguments":"{}"}}]}}]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(message!.RawContent, Is.Null, "No text means no content field.");
            Assert.That(message.Content, Is.Null, "Which is what the adapter reads as an answer without words.");
        }
    }
    
    [Test]
    public void AStreamWhichSaidNothingIsAFailedRound()
    {
        Assert.That(new ChatCompletionToolCallAccumulator().Build(), Is.Null, "A request that failed leaves no lines behind, and a round without a message ends the loop without a second error message.");
    }
    
    [Test]
    public void SourcesOfTheProviderTravelWithTheirLine()
    {
        //
        // Perplexity puts its search results next to the text rather than on a line of their own,
        // which is why the sources are read through the provider's own types.
        //
        var accumulator = new ChatCompletionToolCallAccumulator(_ => [new Source("Example", "https://example.org/", SourceOrigin.LLM)]);
        var part = accumulator.Process(Event("""{"choices":[{"index":0,"delta":{"content":"Hello"}}]}"""));
        
        Assert.That(part.Sources.Select(x => x.URL), Is.EqualTo(new[] { "https://example.org/" }), "Whatever the provider announced on that line reaches the user with it.");
    }

    [Test]
    public void TheLineWithoutChoicesStatesWhatTheRequestCost()
    {
        var accumulator = new ChatCompletionToolCallAccumulator();
        var part = accumulator.Process(Event("""{"choices":[],"usage":{"prompt_tokens":1200,"completion_tokens":345,"total_tokens":1545}}"""));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(part.Usage.IsKnown, Is.True, "The last line of the stream has no choices, and it must not be dropped for that.");
            Assert.That(part.Usage.PromptTokens, Is.EqualTo(1200));
            Assert.That(part.HasContent, Is.False, "It has nothing to show, though.");
        }
    }

    [Test]
    public void AUsageNextToTheLastTextIsReadAsWell()
    {
        //
        // Some providers put the usage on the line which carries the last piece of the answer
        // rather than on a line of its own.
        //
        var accumulator = new ChatCompletionToolCallAccumulator();
        var part = accumulator.Process(Event("""{"choices":[{"index":0,"delta":{"content":"Bye"}}],"usage":{"prompt_tokens":1200,"completion_tokens":2}}"""));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(part.TextDelta, Is.EqualTo("Bye"));
            Assert.That(part.Usage.PromptTokens, Is.EqualTo(1200));
        }
    }

    [TestCase("stop")]
    [TestCase("tool_calls")]
    public void AFinishReasonEndsTheRound(string finishReason)
    {
        var accumulator = Accumulate(
            """{"choices":[{"index":0,"delta":{"content":"Hello."}}]}""",
            $$"""{"choices":[{"index":0,"delta":{},"finish_reason":"{{finishReason}}"}]}""");

        Assert.That(accumulator.End, Is.EqualTo(ToolCallingRoundEnd.COMPLETE), "The model finished the round and said so, also without a [DONE] after it.");
    }

    [TestCase("length")]
    [TestCase("model_length")]
    public void AModelOutOfTokensReachedTheTokenLimit(string finishReason)
    {
        var accumulator = Accumulate(
            """{"choices":[{"index":0,"delta":{"content":"I will check this with a"}}]}""",
            $$"""{"choices":[{"index":0,"delta":{},"finish_reason":"{{finishReason}}"}]}""",
            "[DONE]");

        Assert.That(accumulator.End, Is.EqualTo(ToolCallingRoundEnd.TOKEN_LIMIT), "A stream which closed properly can still carry an answer the model could not finish.");
    }

    [TestCase("[DONE]")]
    [TestCase("""{"choices":[],"usage":{"prompt_tokens":1200,"completion_tokens":2}}""")]
    public void AGatewayWithoutAFinishReasonEndsTheRoundWithWhatComesLast(string lastLine)
    {
        var accumulator = Accumulate("""{"choices":[{"index":0,"delta":{"content":"Hello."}}]}""", lastLine);

        Assert.That(accumulator.End, Is.EqualTo(ToolCallingRoundEnd.COMPLETE), "Either of the two lines which close a stream tells that it was not cut off.");
    }

    [Test]
    public void AStreamWhichJustStoppedWasCutOff()
    {
        //
        // What a proxy leaves behind when it closes a connection which has been quiet for too
        // long: a stream which ends cleanly, in the middle of the answer.
        //
        var accumulator = Accumulate("""{"choices":[{"index":0,"delta":{"content":"I will check this out with a tool."}}]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(accumulator.HasFailed, Is.False, "Nobody reported this end, so the user has not heard of it yet.");
            Assert.That(accumulator.End, Is.EqualTo(ToolCallingRoundEnd.CUT_OFF), "No finish reason, no [DONE], and no usage: the model did not get to finish.");
        }
    }

    [Test]
    public void AStreamWhichBrokeOffWithAnErrorHasFailed()
    {
        var accumulator = Accumulate("""{"choices":[{"index":0,"delta":{"content":"Hel"}}]}""");
        accumulator.Process(ServerSentEvent.STREAM_FAILURE);

        Assert.That(accumulator.HasFailed, Is.True, "The stream reader told the user about the error already, and a second message would say the same.");
    }

    private static ChatCompletionResponseMessage? Read(params string[] data) => Accumulate(data).Build();

    private static ChatCompletionToolCallAccumulator Accumulate(params string[] data)
    {
        var accumulator = new ChatCompletionToolCallAccumulator();
        foreach (var serverSentEvent in Lines(data))
            accumulator.Process(serverSentEvent);

        return accumulator;
    }
    
    private static IEnumerable<ServerSentEvent> Lines(params string[] data) => data.Select(Event);
    
    private static ServerSentEvent Event(string data) => new($"data: {data}", data);
}