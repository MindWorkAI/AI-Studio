using System.Text.Json;

using AIStudio.Provider;
using AIStudio.Provider.Anthropic;
using AIStudio.Provider.OpenAI;

namespace AIStudio.Tests.Provider.ToolCalling;

/// <summary>
/// Checks what is read of the output tokens and the times which providers report next to an answer.
/// </summary>
/// <remarks>
/// The lines are real ones, recorded on 2027-01-01, shortened and with made-up IDs. A test whose lines come from a
/// documentation instead says so in its name: nobody has seen such an answer yet.
/// </remarks>
[TestFixture]
public sealed class OutputTokenUsageTests
{
    [Test]
    public void OpenAICountsTheThinkingAsOutput() => Assert.That(ReadChatCompletion(
        """{"id":"chatcmpl-1","object":"chat.completion.chunk","created":1,"model":"gpt-5.6-sol","service_tier":"default","system_fingerprint":null,"choices":[{"index":0,"delta":{},"finish_reason":"stop"}],"usage":null,"obfuscation":"HQng"}""",
        """{"id":"chatcmpl-1","object":"chat.completion.chunk","created":1,"model":"gpt-5.6-sol","service_tier":"default","system_fingerprint":null,"choices":[],"usage":{"prompt_tokens":27,"completion_tokens":14,"total_tokens":41,"prompt_tokens_details":{"cached_tokens":0,"cache_write_tokens":0,"audio_tokens":0},"completion_tokens_details":{"reasoning_tokens":0,"audio_tokens":0,"accepted_prediction_tokens":0,"rejected_prediction_tokens":0}},"obfuscation":"mgC0"}""",
        "[DONE]").OutputUsage, Is.EqualTo(new OutputTokenUsage(14, 0)));

    [Test]
    public void GoogleNamesTheThinkingOnlyInTheTotal()
    {
        // Every line counts for the answer so far, so the last one counts:
        var thinking = ReadChatCompletion(
            """{"choices":[{"delta":{"content":"9.9 is larger than 9","role":"assistant"},"index":0}],"created":1,"id":"g1","model":"gemini-3.7-flash","object":"chat.completion.chunk","usage":{"completion_tokens":8,"prompt_tokens":23,"total_tokens":257}}""",
            """{"choices":[{"delta":{"content":".11.","role":"assistant"},"index":0}],"created":1,"id":"g1","model":"gemini-3.7-flash","object":"chat.completion.chunk","usage":{"completion_tokens":12,"prompt_tokens":23,"total_tokens":261}}""",
            "[DONE]");

        var toolCall = ReadChatCompletion(
            """{"choices":[{"delta":{"role":"assistant","tool_calls":[{"function":{"arguments":"{\"city\":\"Erewhon\"}","name":"get_weather"},"id":"call_1","index":0,"type":"function"}]},"index":0}],"created":1,"id":"g2","model":"gemini-3.7-flash","object":"chat.completion.chunk","usage":{"completion_tokens":19,"prompt_tokens":72,"total_tokens":185}}""",
            """{"choices":[{"delta":{"role":"assistant"},"finish_reason":"stop","index":0}],"created":1,"id":"g2","model":"gemini-3.7-flash","object":"chat.completion.chunk","usage":{"completion_tokens":19,"prompt_tokens":72,"total_tokens":185}}""",
            "[DONE]");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(thinking.OutputUsage, Is.EqualTo(new OutputTokenUsage(238, 226)));
            Assert.That(thinking.OutputUsage.AnswerTokens, Is.EqualTo(12));
            Assert.That(toolCall.OutputUsage, Is.EqualTo(new OutputTokenUsage(113, 94)));
        }
    }

    [Test]
    public void MistralCountsTheThinkingAsOutput() => Assert.That(ReadChatCompletion(
        """{"id":"m1","object":"chat.completion.chunk","created":1,"model":"mistral-medium-3.5","choices":[{"index":0,"delta":{"content":[{"type":"thinking","thinking":[{"type":"text","text":" larger.\""}]},{"type":"text","text":"9"}]},"finish_reason":null}],"p":"a"}""",
        """{"id":"m1","object":"chat.completion.chunk","created":1,"model":"mistral-medium-3.5","choices":[{"index":0,"delta":{"content":"."},"finish_reason":"stop"}],"usage":{"prompt_tokens":37,"total_tokens":1018,"completion_tokens":981,"prompt_tokens_details":{"cached_tokens":0},"completion_tokens_details":{"reasoning_tokens":972},"service_tier":"standard"},"p":"abc"}""",
        "[DONE]").OutputUsage, Is.EqualTo(new OutputTokenUsage(981, 972)));

    [Test]
    public void HetznerCountsUpWithEveryLine() => Assert.That(ReadChatCompletion(
        """{"id":"chatcmpl-1","object":"chat.completion.chunk","created":1,"model":"zai-org/GLM-5.3","choices":[{"index":0,"delta":{"role":"assistant","content":""},"logprobs":null,"finish_reason":null}],"usage":{"prompt_tokens":33,"total_tokens":33,"completion_tokens":0,"completion_tokens_details":{"reasoning_tokens":0}},"prompt_token_ids":null,"prompt_text":null}""",
        """{"id":"chatcmpl-1","object":"chat.completion.chunk","created":1,"model":"zai-org/GLM-5.3","choices":[{"index":0,"delta":{"reasoning":"The"},"logprobs":null,"finish_reason":null,"token_ids":null}],"usage":{"prompt_tokens":33,"total_tokens":34,"completion_tokens":1,"completion_tokens_details":{"reasoning_tokens":1}},"kv_transfer_params":null}""",
        """{"id":"chatcmpl-1","object":"chat.completion.chunk","created":1,"model":"zai-org/GLM-5.3","choices":[],"usage":{"prompt_tokens":33,"total_tokens":326,"completion_tokens":293,"prompt_tokens_details":{"cached_tokens":0,"created_cache_tokens":0},"completion_tokens_details":{"reasoning_tokens":265}}}""",
        "[DONE]").OutputUsage, Is.EqualTo(new OutputTokenUsage(293, 265)));

    [Test]
    public void VllmCountsTheThinkingAsOutput() => Assert.That(ReadChatCompletion(
        """{"id":"chatcmpl-1","created":1,"model":"Qwen/Qwen3.8-Flash-Next-FP8","object":"chat.completion.chunk","choices":[{"index":0,"delta":{"reasoning_content":"We"},"token_ids":null}]}""",
        """{"id":"chatcmpl-1","created":1,"model":"Qwen/Qwen3.8-Flash-Next-FP8","object":"chat.completion.chunk","system_fingerprint":"vllm-0.29.0","choices":[],"usage":{"completion_tokens":63,"prompt_tokens":74,"total_tokens":137,"completion_tokens_details":{"reasoning_tokens":54}}}""",
        "[DONE]").OutputUsage, Is.EqualTo(new OutputTokenUsage(63, 54)));

    [Test]
    public void GwdgCountsTheThinkingAsOutput() => Assert.That(ReadChatCompletion(
        """{"id":"chatcmpl-1","object":"chat.completion.chunk","created":1,"model":"qwen3.8-27b","choices":[{"index":0,"delta":{"reasoning":"We"},"logprobs":null,"finish_reason":null,"token_ids":null}],"kv_transfer_params":null}""",
        """{"id": "chatcmpl-1", "object": "chat.completion.chunk", "created": 1, "model": "qwen3.8-27b", "choices": [], "usage": {"prompt_tokens": 74, "total_tokens": 146, "completion_tokens": 72, "completion_tokens_details": {"reasoning_tokens": 63}, "cost": 0.0, "cost_currency": "EUR"}, "system_fingerprint": "vllm-0.34.0"}""",
        "[DONE]").OutputUsage, Is.EqualTo(new OutputTokenUsage(72, 63)));

    [Test]
    public void IonosCountsTheThinkingAsOutput() => Assert.That(ReadChatCompletion(
        """{"choices":[{"delta":{"reasoning":"User","tool_calls":null},"finish_reason":null,"index":0,"logprobs":null,"token_ids":null}],"created":1,"id":"chatcmpl-1","model":"openai/gpt-oss-120b","object":"chat.completion.chunk"}""",
        """{"choices":[],"created":1,"id":"chatcmpl-1","model":"openai/gpt-oss-120b","object":"chat.completion.chunk","usage":{"prompt_tokens":88,"completion_tokens":57,"total_tokens":145,"completion_tokens_details":{"reasoning_tokens":39}}}""",
        "[DONE]").OutputUsage, Is.EqualTo(new OutputTokenUsage(57, 39)));

    [Test]
    public void HelmholtzDoesNotSayHowMuchWasThinking()
    {
        var answer = ReadChatCompletion(
            """{"id":"chatcmpl-1","object":"chat.completion.chunk","created":1,"model":"GPT-OSS-120b","choices":[{"index":0,"delta":{"reasoning":"User"},"logprobs":null,"finish_reason":null,"token_ids":null}]}""",
            """{"id":"chatcmpl-1","object":"chat.completion.chunk","created":1,"model":"GPT-OSS-120b","choices":[],"usage":{"prompt_tokens":88,"total_tokens":146,"completion_tokens":58}}""",
            "[DONE]");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.OutputUsage, Is.EqualTo(new OutputTokenUsage(58, null)));
            Assert.That(answer.OutputUsage.AnswerTokens, Is.Null, "How much of it was thinking, nobody said.");
        }
    }

    [Test]
    public void OpenRouterCountsTheThinkingAsOutput() => Assert.That(ReadChatCompletion(
        """{"id":"gen-1","object":"chat.completion.chunk","created":1,"model":"openai/gpt-oss-120b","provider":"BaseTen","service_tier":null,"choices":[{"index":0,"delta":{"content":"","role":"assistant"},"finish_reason":"stop","native_finish_reason":"stop"}],"usage":{"prompt_tokens":99,"completion_tokens":69,"total_tokens":168,"cost":0.000034188,"is_byok":false,"prompt_tokens_details":{"cached_tokens":64,"cache_write_tokens":0,"audio_tokens":0,"video_tokens":0},"cost_details":{"upstream_inference_cost":0.000034188},"completion_tokens_details":{"reasoning_tokens":51,"image_tokens":0,"audio_tokens":0}}}""",
        "[DONE]").OutputUsage, Is.EqualTo(new OutputTokenUsage(69, 51)));

    [Test]
    public void OllamaKnowsTheTimesButNotTheThinking()
    {
        var answer = ReadChatCompletion(
            """{"id":"chatcmpl-1","object":"chat.completion.chunk","created":1,"model":"qwen3.8:latest","system_fingerprint":"fp_ollama","choices":[{"index":0,"delta":{"reasoning":"The"},"finish_reason":null}]}""",
            """{"id":"chatcmpl-1","object":"chat.completion.chunk","created":1,"model":"qwen3.8:latest","system_fingerprint":"fp_ollama","choices":[],"usage":{"prompt_tokens":62,"prompt_tokens_details":{"cached_tokens":0},"completion_tokens":72,"total_tokens":134},"timings":{"prompt_n":62,"prompt_ms":1555,"prompt_per_token_ms":25.080645161290324,"prompt_per_second":39.87138263665595,"predicted_n":72,"predicted_ms":3827,"predicted_per_token_ms":53.15277777777778,"predicted_per_second":18.813692187091718}}""",
            "[DONE]");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.OutputUsage, Is.EqualTo(new OutputTokenUsage(72, null)));
            Assert.That(answer.OutputUsage.AnswerTokens, Is.Null, "How much of it was thinking, nobody said.");
            Assert.That(answer.ServerTimings, Is.EqualTo(new ServerTimings(null, TimeSpan.FromMilliseconds(1555))));
        }
    }

    [Test]
    public void GrokLeavesTheThinkingOutOfTheCompletionAccordingToItsDocumentation() => Assert.That(ReadChatCompletion(
        """{"id":"x1","object":"chat.completion.chunk","created":1,"model":"grok","choices":[],"usage":{"prompt_tokens":32,"completion_tokens":9,"total_tokens":135,"completion_tokens_details":{"reasoning_tokens":94}}}""")
        .OutputUsage, Is.EqualTo(new OutputTokenUsage(103, 94)));

    [Test]
    public void SelfHostedServersStateTheirTimesAccordingToTheSourcesOfVllm()
    {
        var timings = ReadChatCompletion(
            """{"id":"chatcmpl-1","object":"chat.completion.chunk","created":1,"model":"m","choices":[],"usage":{"prompt_tokens":12,"total_tokens":32,"completion_tokens":20},"metrics":{"time_to_first_token_ms":85.2,"generation_time_ms":1240.5,"queue_time_ms":0,"mean_itl_ms":9.1,"tokens_per_second":103.2}}""").ServerTimings;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(timings.Queue, Is.EqualTo(TimeSpan.Zero), "A server with nothing else to do lets nobody wait. That is no missing number.");
            Assert.That(timings.Prefill, Is.EqualTo(TimeSpan.FromMilliseconds(85.2)));
        }
    }

    [Test]
    public void TheResponsesAPIStatesTheOutputAtItsEnd() => Assert.That(ReadResponse(
        """{"type":"response.created","response":{"id":"resp_1","object":"response","status":"in_progress","model":"gpt-5.6-sol","output":[],"usage":null},"sequence_number":0}""",
        """{"type":"response.completed","response":{"id":"resp_1","object":"response","status":"completed","model":"gpt-5.6-sol","output":[{"id":"fc_1","type":"function_call","status":"completed","arguments":"{\"city\":\"Erewhon\"}","call_id":"call_1","name":"get_weather"}],"usage":{"input_tokens":66,"input_tokens_details":{"cached_tokens":0,"cache_write_tokens":0,"cache_write_tokens_details":{"ttl_30m_tokens":0,"ttl_12h_tokens":0}},"output_tokens":41,"output_tokens_details":{"reasoning_tokens":18},"total_tokens":107}},"sequence_number":14}""")
        .OutputUsage, Is.EqualTo(new OutputTokenUsage(41, 18)));

    [Test]
    public void AHostedWebSearchLeavesTheOutputAlone()
    {
        // It adds what it found to the input, which is why the input is not believed then, see ResponsesUsageTests:
        var response = ReadResponse(
            """{"type":"response.completed","response":{"id":"resp_1","object":"response","status":"completed","model":"gpt-5.6-sol","output":[{"type":"web_search_call","id":"ws_1","status":"completed"}],"usage":{"input_tokens":9000,"output_tokens":41,"output_tokens_details":{"reasoning_tokens":18}}}}""");

        Assert.That(response.OutputUsage, Is.EqualTo(new OutputTokenUsage(41, 18)));
    }

    [Test]
    public void AnthropicStatesTheOutputAtItsEnd() => Assert.That(ReadMessage(
        """{"type":"message_start","message":{"model":"claude-opus-5-6","id":"msg_1","type":"message","role":"assistant","content":[],"stop_reason":null,"usage":{"input_tokens":407,"cache_creation_input_tokens":0,"cache_read_input_tokens":0,"output_tokens":17,"service_tier":"standard"}}}""",
        """{"type":"message_delta","delta":{"stop_reason":"tool_use","stop_sequence":null,"stop_details":null,"container":null},"usage":{"input_tokens":407,"cache_creation_input_tokens":0,"cache_read_input_tokens":0,"output_tokens":52,"output_tokens_details":{"thinking_tokens":0}} }""",
        """{"type":"message_stop"}""").OutputUsage, Is.EqualTo(new OutputTokenUsage(52, 0)));

    [Test]
    public void AnthropicStatesTheThinkingAccordingToItsDocumentation() => Assert.That(ReadMessage(
        """{"type":"message_delta","delta":{"stop_reason":"end_turn"},"usage":{"output_tokens":505,"output_tokens_details":{"thinking_tokens":163}}}""")
        .OutputUsage, Is.EqualTo(new OutputTokenUsage(505, 163)));

    [Test]
    public void TheStartOfAnAnthropicMessageStatesNoOutput()
    {
        // The stream may be cut off right after it. The 17 tokens are then not what the model wrote:
        var message = ReadMessage(
            """{"type":"message_start","message":{"model":"claude-opus-5-6","id":"msg_1","type":"message","role":"assistant","content":[],"stop_reason":null,"usage":{"input_tokens":407,"output_tokens":17}}}""");

        Assert.That(message.OutputUsage.IsKnown, Is.False);
    }

    [TestCase("""{"prompt_tokens":25}""", TestName = "NothingButThePrompt")]
    [TestCase("""{"prompt_tokens":25,"completion_tokens":"12","total_tokens":"37"}""", TestName = "TextsInsteadOfNumbers")]
    [TestCase("""{"prompt_tokens":25,"completion_tokens":-1,"total_tokens":-1,"completion_tokens_details":{"reasoning_tokens":-1}}""", TestName = "NumbersBelowZero")]
    [TestCase("""{"prompt_tokens":25,"completion_tokens":1e300,"total_tokens":99999999999,"completion_tokens_details":[1,2]}""", TestName = "NumbersBeyondAllSizes")]
    [TestCase("""{"prompt_tokens":25,"completion_tokens":null,"total_tokens":null,"completion_tokens_details":null}""", TestName = "NullEverywhere")]
    [TestCase("""{"prompt_tokens":25,"completion_tokens":{},"total_tokens":true,"completion_tokens_details":"none"}""", TestName = "OtherShapes")]
    public void AStrangeNumberCostsNothingElse(string usage)
    {
        var data = $$$"""{"id":"chatcmpl-1","choices":[{"index":0,"delta":{"content":"Hi"}}],"usage":{{{usage}}},"metrics":"fast","timings":{"prompt_ms":1e300}}""";
        var accumulator = new ChatCompletionToolCallAccumulator();
        var part = accumulator.Process(new($"data: {data}", data));
        var plainTextLine = JsonSerializer.Deserialize<ChatCompletionDeltaStreamLine>(data, ProviderJsonOptions.OPTIONS)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(accumulator.OutputUsage.IsKnown, Is.False);
            Assert.That(accumulator.ServerTimings.IsKnown, Is.False);
            Assert.That(part.TextDelta, Is.EqualTo("Hi"));
            Assert.That(part.Usage.PromptTokens, Is.EqualTo(25));
            Assert.That(plainTextLine.GetContent().Content, Is.EqualTo("Hi"), "An answer without tools reads the same block.");
            Assert.That(plainTextLine.GetUsage().PromptTokens, Is.EqualTo(25));
        }
    }

    [Test]
    public void AStrangeNumberKeepsNoAnthropicMessageOpen()
    {
        var message = ReadMessage("""{"type":"message_delta","delta":{"stop_reason":"end_turn"},"usage":"none"}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(message.OutputUsage.IsKnown, Is.False);
            Assert.That(message.Build()?.StopReason, Is.EqualTo("end_turn"));
        }
    }

    [Test]
    public void ATotalAloneDoesNotSayWhatWasThinking() => Assert.That(ReadChatCompletion(
        """{"id":"c1","choices":[],"usage":{"prompt_tokens":25,"total_tokens":60}}""").OutputUsage, Is.EqualTo(new OutputTokenUsage(35, null)));

    [Test]
    public void WithoutThePromptATotalSaysNothing() => Assert.That(ReadChatCompletion(
        """{"id":"c1","choices":[],"usage":{"prompt_tokens":0,"completion_tokens":12,"total_tokens":60}}""").OutputUsage, Is.EqualTo(new OutputTokenUsage(12, null)));

    [Test]
    public void AZeroStaysOnlyWhileNothingDisprovesIt()
    {
        var zeros = new OutputTokenUsage(0, 0);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(zeros.WithoutDisprovedZeros(hasOutput: false, hasThinking: false), Is.EqualTo(zeros), "The model said nothing, and that is a number.");
            Assert.That(zeros.WithoutDisprovedZeros(hasOutput: true, hasThinking: false), Is.EqualTo(new OutputTokenUsage(null, 0)));
            Assert.That(zeros.WithoutDisprovedZeros(hasOutput: true, hasThinking: true).IsKnown, Is.False);
            Assert.That(new OutputTokenUsage(72, 10).WithoutDisprovedZeros(hasOutput: true, hasThinking: true), Is.EqualTo(new OutputTokenUsage(72, 10)));
        }
    }

    [TestCase(100, 30, 70)]
    [TestCase(100, 0, 100)]
    [TestCase(30, 30, 0)]
    [TestCase(30, 100, null, Description = "A provider which leaves the thinking out of the output, without a total which would tell.")]
    [TestCase(100, null, null)]
    [TestCase(null, 30, null)]
    public void TheAnswerIsWhatTheThinkingLeavesOver(int? totalTokens, int? thinkingTokens, int? expectedAnswerTokens) => Assert.That(new OutputTokenUsage(totalTokens, thinkingTokens).AnswerTokens, Is.EqualTo(expectedAnswerTokens));

    private static ChatCompletionToolCallAccumulator ReadChatCompletion(params string[] lines)
    {
        var accumulator = new ChatCompletionToolCallAccumulator();
        foreach (var line in lines)
            accumulator.Process(new($"data: {line}", line));

        return accumulator;
    }

    private static ResponsesStreamAccumulator ReadResponse(params string[] lines)
    {
        var accumulator = new ResponsesStreamAccumulator();
        foreach (var line in lines)
            accumulator.Process(new($"data: {line}", line));

        return accumulator;
    }

    private static AnthropicMessageStreamAccumulator ReadMessage(params string[] lines)
    {
        var accumulator = new AnthropicMessageStreamAccumulator();
        foreach (var line in lines)
            accumulator.Process(new($"data: {line}", line));

        return accumulator;
    }
}