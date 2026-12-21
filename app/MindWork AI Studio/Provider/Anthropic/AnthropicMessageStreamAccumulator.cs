using System.Text.Json;

using AIStudio.Tools.ToolCallingSystem.Harness;

namespace AIStudio.Provider.Anthropic;

/// <summary>
/// Reads a streamed Anthropic messages call back into the answer the tool calling loop works with.
/// </summary>
/// <remarks>
/// Anthropic streams a message as a set of content blocks which open, grow, and close, correlated
/// by their index and interleaved with one another. This type keeps one builder per index and
/// hands out text as it arrives; everything else is bookkeeping until the message ends.<br/><br/>
/// No HTTP, no dependency injection, no provider: what happens here are decisions about bytes,
/// and those are the decisions worth having a test for.
/// </remarks>
public sealed class AnthropicMessageStreamAccumulator
{
    private const string EVENT_MESSAGE_START = "message_start";
    private const string EVENT_BLOCK_START = "content_block_start";
    private const string EVENT_BLOCK_DELTA = "content_block_delta";
    private const string EVENT_BLOCK_STOP = "content_block_stop";
    private const string EVENT_MESSAGE_DELTA = "message_delta";
    private const string EVENT_MESSAGE_STOP = "message_stop";
    
    private const string DELTA_TEXT = "text_delta";
    private const string DELTA_THINKING = "thinking_delta";

    private const string TYPE_THINKING = "thinking";
    private const string TYPE_REDACTED_THINKING = "redacted_thinking";

    /// <summary>
    /// The stop reasons of a model which reached a limit of tokens: its limit of output tokens, or
    /// its context window while it was still writing.
    /// </summary>
    private static readonly HashSet<string> STOP_REASONS_OF_A_TOKEN_LIMIT = ["max_tokens", "model_context_window_exceeded"];

    private readonly Dictionary<int, AnthropicContentBlockBuilder> openBlocks = [];
    private readonly SortedDictionary<int, JsonElement> finishedBlocks = [];
    private readonly Dictionary<string, string> unparsableToolArguments = [];
    private string stopReason = string.Empty;
    private bool messageEnded;
    private bool hasReadAnything;
    private bool hasStreamFailed;

    /// <summary>
    /// Whether there is no round to hand on: the stream broke off with an error, or it said nothing
    /// at all, which is how a failed request looks from here.
    /// </summary>
    /// <remarks>
    /// Both were reported where they happened, by the stream reader, so neither needs a message of
    /// its own.
    /// </remarks>
    public bool HasFailed => this.hasStreamFailed || !this.hasReadAnything;

    /// <summary>
    /// How the round ended, read off the end of the stream.
    /// </summary>
    /// <remarks>
    /// A message which never ended was cut off. One which ended names its stop reason, and two of
    /// them say that the model ran out of tokens.
    /// </remarks>
    public ToolCallingRoundEnd End => !this.messageEnded ? ToolCallingRoundEnd.CUT_OFF
        : STOP_REASONS_OF_A_TOKEN_LIMIT.Contains(this.stopReason) ? ToolCallingRoundEnd.TOKEN_LIMIT
        : ToolCallingRoundEnd.COMPLETE;
    
    /// <summary>
    /// Takes the next event of the stream and returns what it has to show.
    /// </summary>
    /// <param name="serverSentEvent">The event to read.</param>
    /// <returns>The text of this event, empty when it carried none, and the usage of the message start.</returns>
    public AnthropicStreamPart Process(ServerSentEvent serverSentEvent)
    {
        if (serverSentEvent.IsStreamFailure)
            this.hasStreamFailed = true;

        if (serverSentEvent.Data.Length is 0)
            return AnthropicStreamPart.Nothing;

        AnthropicStreamLine line;
        try
        {
            line = JsonSerializer.Deserialize<AnthropicStreamLine>(serverSentEvent.Data, ProviderJsonOptions.OPTIONS);
        }
        catch (JsonException)
        {
            // A line we cannot read is a line we skip, exactly as the plain text path does:
            return AnthropicStreamPart.Nothing;
        }

        this.hasReadAnything = true;
        switch (line.Type)
        {
            case EVENT_MESSAGE_START:
                //
                // What the request carried, read the same way as on the plain text path and for
                // the same reason: the start states this request alone, cf. ResponseStreamLine.
                //
                var usage = line.Message?.Usage?.ToTokenUsage() ?? TokenUsage.UNKNOWN;
                return usage.IsKnown ? new AnthropicStreamPart(string.Empty, usage) : AnthropicStreamPart.Nothing;

            case EVENT_BLOCK_START:
                var startedBlock = new AnthropicContentBlockBuilder(line.ContentBlock);
                this.openBlocks[line.Index] = startedBlock;

                //
                // Where thinking starts and ends tells how long the model thought, also when its
                // thoughts arrive without text, as redacted ones always do:
                //
                return MarksThinking(startedBlock);
            
            case EVENT_BLOCK_DELTA:
                if (!this.openBlocks.TryGetValue(line.Index, out var openBlock))
                {
                    //
                    // A delta for a block which never opened. Only text can be salvaged from
                    // that: a tool use without its ID and name is unanswerable, and thinking
                    // without its signature would have the next round refused. Text is kept as a
                    // block of its own so that what the user reads is what the model is told it
                    // said.
                    //
                    if (line.Delta.Type is not DELTA_TEXT)
                        return AnthropicStreamPart.Nothing;

                    openBlock = new AnthropicContentBlockBuilder(EmptyTextBlock());
                    this.openBlocks[line.Index] = openBlock;
                }

                //
                // The block keeps its thinking for the next round either way. A copy goes out apart
                // from the text, which tells that the model thinks:
                //
                var textDelta = openBlock.Append(line.Delta);
                if (line.Delta.Type is DELTA_THINKING && !string.IsNullOrEmpty(line.Delta.Thinking))
                    return AnthropicStreamPart.Nothing with { ThinkingDelta = line.Delta.Thinking };

                return new AnthropicStreamPart(textDelta);
            
            case EVENT_BLOCK_STOP:
                if (!this.openBlocks.Remove(line.Index, out var finishedBlock))
                    return AnthropicStreamPart.Nothing;

                this.Finish(line.Index, finishedBlock);
                return MarksThinking(finishedBlock);
            
            case EVENT_MESSAGE_DELTA:
                //
                // The stop reason ends the message as surely as the closing event does. Taking
                // both means a gateway which sends only one of them still gets a round out.
                //
                if (!string.IsNullOrWhiteSpace(line.Delta.StopReason))
                {
                    this.stopReason = line.Delta.StopReason;
                    this.messageEnded = true;
                }
                
                return AnthropicStreamPart.Nothing;
            
            case EVENT_MESSAGE_STOP:
                this.messageEnded = true;
                this.MaterializeOpenBlocks();
                return AnthropicStreamPart.Nothing;
            
            default:
                return AnthropicStreamPart.Nothing;
        }
    }
    
    /// <summary>
    /// Builds the answer of the round from everything the stream said.
    /// </summary>
    /// <returns>
    /// The answer, or null when the stream ended before the message did. Null is how a failed
    /// request and a stream cut off mid-sentence look from here, and both end the round; HasFailed
    /// and End tell them apart.
    /// </returns>
    public AnthropicResponse? Build()
    {
        if (!this.messageEnded)
            return null;

        // Blocks whose closing event never came are finished here rather than dropped:
        this.MaterializeOpenBlocks();
        
        return new AnthropicResponse
        {
            StopReason = this.stopReason,
            Content = [..this.finishedBlocks.Values],
            UnparsableToolInputs = this.unparsableToolArguments,
        };
    }
    
    private void MaterializeOpenBlocks()
    {
        foreach (var (index, builder) in this.openBlocks)
            this.Finish(index, builder);
        
        this.openBlocks.Clear();
    }
    
    private void Finish(int index, AnthropicContentBlockBuilder builder)
    {
        this.finishedBlocks[index] = builder.Build();
        
        // Read after the block was built, because that is when the arguments are parsed:
        if (builder.UnparsableToolArguments is not null && !string.IsNullOrWhiteSpace(builder.ToolUseId))
            this.unparsableToolArguments[builder.ToolUseId] = builder.UnparsableToolArguments;
    }
    
    /// <summary>
    /// The part for the start or the end of a block: one which marks the thinking of the model for a block
    /// of thoughts, redacted or not, and nothing for every other block.
    /// </summary>
    private static AnthropicStreamPart MarksThinking(AnthropicContentBlockBuilder block) => block.BlockType is TYPE_THINKING or TYPE_REDACTED_THINKING
        ? AnthropicStreamPart.Nothing with { IsThinking = true }
        : AnthropicStreamPart.Nothing;

    private static JsonElement EmptyTextBlock()
    {
        using var document = JsonDocument.Parse("""{"type":"text","text":""}""");
        return document.RootElement.Clone();
    }
}