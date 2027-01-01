using System.Text.Json.Serialization;

namespace AIStudio.Agents.Sessions;

/// <summary>
/// Something which happened in a session of the agent team: one line of the file events.jsonl.
/// </summary>
/// <remarks>
/// Lines are only ever added, so what a newer version of AI Studio wrote stays as it is.
/// </remarks>
public sealed class AgentSessionEvent
{
    /// <summary>
    /// When it happened.
    /// </summary>
    public DateTimeOffset Time { get; set; }

    /// <summary>
    /// What happened, by the name the file keeps, e.g., RUN_STARTED.
    /// </summary>
    [JsonPropertyName("kind")]
    public string KindName { get; set; } = nameof(AgentSessionEventKind.UNKNOWN);

    /// <summary>
    /// What happened; UNKNOWN when only a newer version of AI Studio knows it.
    /// </summary>
    [JsonIgnore]
    public AgentSessionEventKind Kind
    {
        get => EnumNames<AgentSessionEventKind>.Find(this.KindName) ?? AgentSessionEventKind.UNKNOWN;
        set => this.KindName = value.ToString();
    }

    /// <summary>
    /// The number of the run it happened in, or null when it concerns the whole session.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? RunId { get; set; }

    /// <summary>
    /// The number of the step of the plan it concerns, or null.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? StepId { get; set; }

    /// <summary>
    /// What else there is to say, e.g., the new status or the ID of the tool, or null.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Detail { get; set; }
}