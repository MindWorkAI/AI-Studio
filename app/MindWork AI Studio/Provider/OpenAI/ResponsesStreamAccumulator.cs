using System.Text.Json;

using AIStudio.Tools.ToolCallingSystem.Harness;

namespace AIStudio.Provider.OpenAI;

/// <summary>
/// Reads a streamed Responses API call back into the response the tool calling loop works with.
/// </summary>
/// <remarks>
/// The API repeats the whole response when it is done, reasoning items included, so nothing has
/// to be reassembled from fragments: that closing event is the round. What this type does beyond
/// taking it is hand out text and sources while they arrive, and keep the finished output items
/// as a fallback for gateways which never send that closing event.<br/><br/>
/// No HTTP, no dependency injection, no provider: everything here is a decision about bytes, and
/// those are the decisions worth having a test for.
/// </remarks>
public sealed class ResponsesStreamAccumulator
{
    private const string EVENT_COMPLETED = "response.completed";
    private const string EVENT_INCOMPLETE = "response.incomplete";
    private const string EVENT_TEXT_DELTA = "response.output_text.delta";
    private const string EVENT_ANNOTATION_ADDED = "response.output_text.annotation.added";
    private const string EVENT_OUTPUT_ITEM_ADDED = "response.output_item.added";
    private const string EVENT_OUTPUT_ITEM_DONE = "response.output_item.done";
    private const string EVENT_REASONING_SUMMARY_DELTA = "response.reasoning_summary_text.delta";
    private const string EVENT_REASONING_DELTA = "response.reasoning_text.delta";
    private const string INCOMPLETE_REASON_TOKEN_LIMIT = "max_output_tokens";
    
    private readonly List<JsonElement> completedOutputItems = [];
    private ResponsesResponse? completedResponse;
    private bool hasReadAnything;
    private bool hasStreamFailed;
    private int openOutputItemCount;
    private string? incompleteReason;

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
    /// The completed event ends a round, and so does the incomplete one, which names its reason.
    /// A gateway which sends neither still ended its round when every output item it opened was
    /// done as well. An item still open, or none at all, means that the stream was cut off.
    /// </remarks>
    public ToolCallingRoundEnd End => this.incompleteReason switch
    {
        INCOMPLETE_REASON_TOKEN_LIMIT => ToolCallingRoundEnd.TOKEN_LIMIT,

        // Any other reason, such as the content filter, is the provider ending the round on purpose:
        not null => ToolCallingRoundEnd.COMPLETE,

        _ when this.completedResponse is not null => ToolCallingRoundEnd.COMPLETE,
        _ when this.openOutputItemCount > 0 || this.completedOutputItems.Count is 0 => ToolCallingRoundEnd.CUT_OFF,
        _ => ToolCallingRoundEnd.COMPLETE,
    };
    
    /// <summary>
    /// Takes the next event of the stream and returns what it has to show.
    /// </summary>
    /// <param name="serverSentEvent">The event to read.</param>
    /// <returns>The text and sources of this event, both empty when it carried neither, and the usage of the completed event.</returns>
    public ResponsesStreamPart Process(ServerSentEvent serverSentEvent)
    {
        if (serverSentEvent.IsStreamFailure)
            this.hasStreamFailed = true;

        if (serverSentEvent.Data.Length is 0)
            return ResponsesStreamPart.Nothing;

        string eventType;
        bool marksThinking;
        try
        {
            using var document = JsonDocument.Parse(serverSentEvent.Data);
            var root = document.RootElement;
            if (root.ValueKind is not JsonValueKind.Object ||
                !root.TryGetProperty("type", out var typeProperty) ||
                typeProperty.ValueKind is not JsonValueKind.String)
                return ResponsesStreamPart.Nothing;

            eventType = typeProperty.GetString() ?? string.Empty;
            marksThinking = ResponsesReasoningItems.MarksThinking(root);
            this.hasReadAnything = true;

            //
            // Which items are still open tells a round cut off in the middle of an item from one
            // whose gateway never sends the completed event. Counted here, before a reasoning item
            // returns below:
            //
            if (eventType is EVENT_OUTPUT_ITEM_ADDED)
                this.openOutputItemCount++;
            else if (eventType is EVENT_OUTPUT_ITEM_DONE)
                this.openOutputItemCount = Math.Max(0, this.openOutputItemCount - 1);
            else if (eventType is EVENT_INCOMPLETE)
                this.incompleteReason = ReadIncompleteReason(root);

            //
            // The item is cloned because its document is disposed at the end of this block, and
            // an element which outlives its document reads memory that is no longer there.
            //
            if (eventType is EVENT_OUTPUT_ITEM_DONE && root.TryGetProperty("item", out var outputItem))
                this.completedOutputItems.Add(outputItem.Clone());
        }
        catch (JsonException)
        {
            // A line we cannot read is a line we skip, exactly as the plain text path does:
            return ResponsesStreamPart.Nothing;
        }

        //
        // The API mostly keeps its reasoning to itself: all it says is that a reasoning item opened,
        // and then nothing until the item is done. Both tell where the model starts and ends to think.
        // The item which ends it is kept above all the same, for the next request:
        //
        if (marksThinking)
            return ResponsesStreamPart.Reasoning;

        switch (eventType)
        {
            case EVENT_COMPLETED:
                var completedLine = TryDeserialize<ResponsesCompletedStreamLine>(serverSentEvent.Data);
                this.completedResponse = completedLine?.Response ?? this.completedResponse;

                //
                // What the request carried, read the same way as on the plain text path and with
                // the same exception, a response which ran a hosted tool, cf. ResponsesResponse.
                //
                var usage = completedLine?.GetUsage() ?? TokenUsage.UNKNOWN;
                return usage.IsKnown ? new ResponsesStreamPart(string.Empty, [], usage) : ResponsesStreamPart.Nothing;
            
            case EVENT_TEXT_DELTA:
                var deltaLine = TryDeserialize<ResponsesDeltaStreamLine>(serverSentEvent.Data);
                if (deltaLine is null || !deltaLine.ContainsContent())
                    return ResponsesStreamPart.Nothing;

                return new ResponsesStreamPart(deltaLine.GetContent().Content, []);
            
            case EVENT_ANNOTATION_ADDED:
                var annotationLine = TryDeserialize<ResponsesAnnotationStreamLine>(serverSentEvent.Data);
                if (annotationLine is null || !annotationLine.ContainsSources())
                    return ResponsesStreamPart.Nothing;

                return new ResponsesStreamPart(string.Empty, annotationLine.GetSources());

            // Reasoning which does arrive as text, as a summary or from an open model:
            case EVENT_REASONING_SUMMARY_DELTA or EVENT_REASONING_DELTA:
                return ResponsesStreamPart.Reasoning;

            default:
                return ResponsesStreamPart.Nothing;
        }
    }
    
    /// <summary>
    /// Builds the response of the round from everything the stream said.
    /// </summary>
    /// <returns>
    /// The response, or null when the stream ended before it said anything usable. Null is how a
    /// failed request and a truncated stream look from here, and both end the round.
    /// </returns>
    public ResponsesResponse? Build()
    {
        if (this.completedResponse is not null)
            return this.completedResponse;

        if (this.completedOutputItems.Count is 0)
            return null;

        //
        // No closing event came, although the provider closed the stream: some gateways never send
        // it. So the round is put back together from the items which did come. Reasoning items are
        // among them, which is what the next request needs to continue. Whether the model finished
        // the round is what End tells.
        //
        return new ResponsesResponse
        {
            Output = [..this.completedOutputItems],
        };
    }
    
    /// <summary>
    /// Reads why a response ended as incomplete, empty when the event does not say.
    /// </summary>
    private static string ReadIncompleteReason(JsonElement root) =>
        root.TryGetProperty("response", out var response) && response.ValueKind is JsonValueKind.Object &&
        response.TryGetProperty("incomplete_details", out var details) && details.ValueKind is JsonValueKind.Object &&
        details.TryGetProperty("reason", out var reason) && reason.ValueKind is JsonValueKind.String
            ? reason.GetString() ?? string.Empty
            : string.Empty;

    private static T? TryDeserialize<T>(string json) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, ProviderJsonOptions.OPTIONS);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}