using System.Text.Json.Serialization;

namespace AIStudio.Chat;

/// <summary>
/// One step in which a model thought while it wrote an answer, see ContentText.ThinkingSteps.
/// </summary>
/// <remarks>
/// A model which calls tools may think again after each call, which is why an answer holds a list of
/// these, and each knows its place among the calls. What the model thought is not kept, only when.
/// </remarks>
public sealed record ThinkingStep
{
    /// <summary>
    /// When the first part of this step arrived.
    /// </summary>
    public DateTimeOffset StartedAt { get; set; }

    /// <summary>
    /// When the last part of this step arrived.
    /// </summary>
    public DateTimeOffset EndedAt { get; set; }

    /// <summary>
    /// How many tool calls the answer held when this step began, which places it among them.
    /// </summary>
    public int ToolCallsBefore { get; set; }

    /// <summary>
    /// How long the text of the answer was when this step began, which places it in the text.
    /// </summary>
    public int TextLength { get; set; }

    /// <summary>
    /// How long the model thought in this step.
    /// </summary>
    [JsonIgnore]
    public TimeSpan Duration => this.EndedAt - this.StartedAt;
}