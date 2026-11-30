using System.Text.Json;

using AIStudio.Provider;
using AIStudio.Provider.OpenAI;

using AnthropicResponseStreamLine = AIStudio.Provider.Anthropic.ResponseStreamLine;

namespace AIStudio.Tests.Provider;

/// <summary>
/// Checks that the thoughts a model streams next to a plain answer arrive apart from its text.
/// </summary>
/// <remarks>
/// The text is what gets copied, exported, and sent with the next request, so a thought must never end
/// up in it. And a line which carries nothing but a thought must still get through, or the answer
/// would never know that the model thought.
/// </remarks>
[TestFixture]
public sealed class StreamedReasoningTests
{
    [TestCase("""{"reasoning_content":"Weighing it."}""", "Weighing it.", Description = "The name vLLM and DeepSeek use.")]
    [TestCase("""{"reasoning":"Weighing it."}""", "Weighing it.", Description = "The name Ollama, OpenRouter, and Groq use.")]
    [TestCase("""{"reasoning_content":"Weighing it.","reasoning":"Weighing it."}""", "Weighing it.", Description = "A server which sends both names is read once.")]
    [TestCase("""{"reasoning":{"effort":"high"}}""", "", Description = "Anything but a text is no thought.")]
    [TestCase("""{"content":[{"type":"thinking","thinking":[{"type":"text","text":"Weighing it."}]}]}""", "Weighing it.", Description = "Mistral sends thinking parts within the content.")]
    [TestCase("""{"content":"Hi"}""", "", Description = "A line of the answer carries no thought.")]
    public void AChatCompletionLineCarriesItsThoughtApart(string delta, string expected)
    {
        var line = JsonSerializer.Deserialize<ChatCompletionDeltaStreamLine>(
            $$"""{"id":"chatcmpl-1","object":"chat.completion.chunk","created":1,"model":"m","choices":[{"index":0,"delta":{{delta}}}]}""",
            ProviderJsonOptions.OPTIONS);

        var chunk = line!.GetContent();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(line.ContainsContent(), Is.True, "A line with a choice gets through.");
            Assert.That(chunk.Reasoning, Is.EqualTo(expected));
            Assert.That(chunk.Content, Does.Not.Contain("Weighing"), "The thought never becomes text.");
        }
    }

    [Test]
    public void AnAnthropicThinkingLineGetsThroughWithoutText()
    {
        var line = JsonSerializer.Deserialize<AnthropicResponseStreamLine>(
            """{"type":"content_block_delta","index":0,"delta":{"type":"thinking_delta","thinking":"Let me consider this."}}""",
            ProviderJsonOptions.OPTIONS);

        var chunk = line.GetContent();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(line.ContainsContent(), Is.True, "A line with nothing but a thought gets through.");
            Assert.That(chunk.Reasoning, Is.EqualTo("Let me consider this."));
            Assert.That(chunk.Content, Is.Empty, "The thought never becomes text.");
        }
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
            Assert.That(parts.All(part => part.IsThinking), Is.True, "Both the start and the end mark the thinking.");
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
            Assert.That(chunk.IsThinking, Is.True);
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
            Assert.That(new ContentStreamChunk(string.Empty, []) { Reasoning = "Hmm." }.IsOnlyThinking, Is.True, "A piece of a thought.");
            Assert.That(new ContentStreamChunk(string.Empty, []) { IsThinking = true }.IsOnlyThinking, Is.True, "A mark of thinking without text.");
            Assert.That(new ContentStreamChunk("The answer.", []) { Reasoning = "Hmm." }.IsOnlyThinking, Is.False, "Text always goes out.");
            Assert.That(new ContentStreamChunk(string.Empty, []).IsOnlyThinking, Is.False, "An empty chunk goes out as it always did.");
        }
    }

    [Test]
    public void AnAnthropicTextLineCarriesNoThought()
    {
        var line = JsonSerializer.Deserialize<AnthropicResponseStreamLine>(
            """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"The answer."}}""",
            ProviderJsonOptions.OPTIONS);

        var chunk = line.GetContent();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(chunk.Content, Is.EqualTo("The answer."));
            Assert.That(chunk.Reasoning, Is.Empty);
        }
    }
}