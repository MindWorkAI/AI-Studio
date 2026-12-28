using System.Text.Json;
using System.Text.Json.Serialization;

namespace AIStudio.Chat.Charts;

/// <summary>
/// A chart which a tool placed into an answer.
/// </summary>
/// <remarks>
/// The text of the answer holds an anchor with the ID of the chart, followed by a Markdown table of its
/// data, see <see cref="ChatChartMarkdown"/>. The text stays canonical: copying, exporting, sending it on,
/// and the model in a later message all read the table. Only the chat view looks up the chart by its ID
/// and shows it in place of the table.
/// </remarks>
public sealed class ChatChart
{
    /// <summary>
    /// The ID of the chart within its answer, as written in its anchor.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// The ID of the tool call which created the chart, to relate it to the trace of that call.
    /// </summary>
    public string ToolCallId { get; set; } = string.Empty;

    /// <summary>
    /// What the chart shows.
    /// </summary>
    public ChatChartSpec Spec { get; set; } = new();

    /// <summary>
    /// What a newer version of AI Studio stored in addition, kept as it is; null when there is nothing.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownProperties { get; set; }

    /// <summary>
    /// Copies the chart, so that a clone of a message never shares it.
    /// </summary>
    public ChatChart DeepClone() => new()
    {
        Id = this.Id,
        ToolCallId = this.ToolCallId,
        Spec = this.Spec.DeepClone(),
        UnknownProperties = this.UnknownProperties is null ? null : new(this.UnknownProperties),
    };
}