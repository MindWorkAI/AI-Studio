using System.Text.Json;

namespace AIStudio.Provider.OpenAI;

/// <summary>
/// Tells where a model starts and ends to think in a streamed answer of the Responses API.
/// </summary>
/// <remarks>
/// OpenAI never shows the thoughts themselves, but every answer of a reasoning model holds a reasoning
/// item: added to the output when the model starts to think and done when it ends, even when no summary
/// was asked for. That is enough to show that, and how long, the model thought, see
/// ContentStreamChunk.IsReasoning.
/// </remarks>
public static class ResponsesReasoningItems
{
    private const string EVENT_OUTPUT_ITEM_ADDED = "response.output_item.added";
    private const string EVENT_OUTPUT_ITEM_DONE = "response.output_item.done";
    private const string TYPE_REASONING = "reasoning";

    /// <summary>
    /// Whether a line of the stream adds or completes a reasoning item.
    /// </summary>
    /// <param name="line">The line, read as JSON.</param>
    /// <returns>True for the start or the end of the thinking.</returns>
    public static bool MarksThinking(JsonElement line) =>
        line.ValueKind is JsonValueKind.Object
        && line.TryGetProperty("type", out var eventType)
        && eventType.ValueKind is JsonValueKind.String
        && eventType.GetString() is EVENT_OUTPUT_ITEM_ADDED or EVENT_OUTPUT_ITEM_DONE
        && line.TryGetProperty("item", out var item)
        && item.ValueKind is JsonValueKind.Object
        && item.TryGetProperty("type", out var itemType)
        && itemType.ValueKind is JsonValueKind.String
        && itemType.GetString() is TYPE_REASONING;

    /// <summary>
    /// Whether a line of the stream adds or completes a reasoning item, for a path which reads the line
    /// as text.
    /// </summary>
    /// <param name="data">The data of the line.</param>
    /// <returns>True for the start or the end of the thinking; false for every other line, and for one
    /// which is no JSON.</returns>
    public static bool MarksThinking(string data)
    {
        // Most lines are pieces of text, which need no parsing to tell they are none of these:
        if (!data.Contains(EVENT_OUTPUT_ITEM_ADDED, StringComparison.Ordinal) && !data.Contains(EVENT_OUTPUT_ITEM_DONE, StringComparison.Ordinal))
            return false;

        try
        {
            using var document = JsonDocument.Parse(data);
            return MarksThinking(document.RootElement);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}