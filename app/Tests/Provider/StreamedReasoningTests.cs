using System.Text.Json;

using AIStudio.Provider;
using AIStudio.Provider.OpenAI;

using AnthropicResponseStreamLine = AIStudio.Provider.Anthropic.ResponseStreamLine;

namespace AIStudio.Tests.Provider;

/// <summary>
/// Checks that the lines of a stream say where a model thinks, also where they carry no thought to read.
/// </summary>
/// <remarks>
/// A line which carries nothing but the mark of thinking must still get through, or the answer would never
/// know that, and how long, the model thought. Which lines carry thoughts as text is what ReasoningSignalTests
/// check.
/// </remarks>
[TestFixture]
public sealed class StreamedReasoningTests
{
    [TestCase("""{"reasoning_content":"\n\n"}""", Description = "The name vLLM and DeepSeek use.")]
    [TestCase("""{"reasoning":"\n\n"}""", Description = "The name Ollama, OpenRouter, and Groq use.")]
    public void BlankThoughtsAreNoReasoning(string delta)
    {
        //
        // A server whose model has its thinking switched off may still send the blank lines of an empty
        // thought. The model does not think, so the answer must not say so:
        //
        var line = JsonSerializer.Deserialize<ChatCompletionDeltaStreamLine>(
            $$"""{"id":"chatcmpl-1","object":"chat.completion.chunk","created":1,"model":"m","choices":[{"index":0,"delta":{{delta}}}]}""",
            ProviderJsonOptions.OPTIONS);

        Assert.That(line!.GetContent().IsReasoning, Is.False);
    }

    [TestCase("""{"type":"response.output_item.added","output_index":0,"item":{"type":"reasoning","id":"rs_1","summary":[]}}""", true, Description = "OpenAI's reasoning starts, without a summary.")]
    [TestCase("""{"type":"response.output_item.done","output_index":0,"item":{"type":"reasoning","id":"rs_1","summary":[]}}""", true, Description = "And ends.")]
    [TestCase("""{"type":"response.output_item.added","output_index":1,"item":{"type":"message","id":"msg_1","role":"assistant","content":[]}}""", false, Description = "The answer itself is no thinking.")]
    [TestCase("""{"type":"response.output_text.delta","delta":"Hi"}""", false, Description = "Nor is its text.")]
    [TestCase("not json", false)]
    public void AResponsesLineTellsWhereTheModelThinks(string data, bool marksThinking) =>
        Assert.That(ResponsesReasoningItems.MarksThinking(data), Is.EqualTo(marksThinking));

    [Test]
    public void TheToolPathOfTheResponsesApiMarksTheThinkingAndKeepsItsItem()
    {
        //
        // The reasoning item goes back with the next round, so marking the thinking must not cost it:
        //
        var accumulator = new ResponsesStreamAccumulator();
        var parts = new[]
            {
                """{"type":"response.output_item.added","output_index":0,"item":{"type":"reasoning","id":"rs_1","summary":[]}}""",
                """{"type":"response.output_item.done","output_index":0,"item":{"type":"reasoning","id":"rs_1","summary":[]}}""",
            }
            .Select(data => accumulator.Process(new ServerSentEvent($"data: {data}", data)))
            .ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parts.All(part => part.IsReasoning), Is.True, "Both the start and the end mark the thinking.");
            Assert.That(parts.Any(part => part.HasContent), Is.False, "Nothing of it becomes text.");
            Assert.That(accumulator.Build()?.Output.Count, Is.EqualTo(1), "The completed reasoning item is kept for the next round.");
        }
    }

    [TestCase("""{"type":"content_block_start","index":0,"content_block":{"type":"thinking","thinking":""}}""", Description = "A block of thoughts opens.")]
    [TestCase("""{"type":"content_block_start","index":0,"content_block":{"type":"redacted_thinking","data":"EmwKAhgBEgy3"}}""", Description = "A redacted block, whose thoughts are never shown.")]
    [TestCase("""{"type":"content_block_delta","index":0,"delta":{"type":"signature_delta","signature":"EqQBCgIYAhIM"}}""", Description = "The signature which ends a block of thoughts.")]
    public void AnAnthropicLineWithoutTextStillMarksTheThinking(string data)
    {
        var line = JsonSerializer.Deserialize<AnthropicResponseStreamLine>(data, ProviderJsonOptions.OPTIONS);

        var chunk = line.GetContent();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(line.ContainsContent(), Is.True, "The line gets through, so that the answer knows the model thinks.");
            Assert.That(chunk.IsReasoning, Is.True);
            Assert.That(chunk.Content, Is.Empty, "Nothing of it becomes text.");
        }
    }

    [Test]
    public void OnlyAChunkWithNothingButThinkingIsOnlyThinking()
    {
        //
        // Of a run of such chunks only the first one goes out. A chunk with anything else in it always
        // goes out, so that nothing of the answer can get lost that way:
        //
        using (Assert.EnterMultipleScope())
        {
            Assert.That(new ContentStreamChunk(string.Empty, []) { IsReasoning = true }.IsOnlyThinking, Is.True, "A mark of thinking without text.");
            Assert.That(new ContentStreamChunk("The answer.", []) { IsReasoning = true }.IsOnlyThinking, Is.False, "Text always goes out.");
            Assert.That(new ContentStreamChunk(string.Empty, [], TokenUsage.Of(42)) { IsReasoning = true }.IsOnlyThinking, Is.False, "So does what the request cost.");
            Assert.That(new ContentStreamChunk(string.Empty, []).IsOnlyThinking, Is.False, "An empty chunk goes out as it always did.");
        }
    }
}