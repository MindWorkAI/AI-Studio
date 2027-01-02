using System.Text.Json.Serialization;

namespace AIStudio.Agents.Harnesses;

/// <summary>
/// One way from a station of an agent team to another: an arrow in its diagram.
/// </summary>
public sealed class AgentFlowHandover
{
    /// <summary>
    /// The ID of the station the work comes from.
    /// </summary>
    public string From { get; set; } = string.Empty;

    /// <summary>
    /// The ID of the station the work goes to.
    /// </summary>
    public string To { get; set; } = string.Empty;

    /// <summary>
    /// How the work gets there.
    /// </summary>
    public AgentFlowHandoverKind Kind { get; set; }

    /// <summary>
    /// How the first station has to end for this way. A station which decides something has one way for each decision.
    /// </summary>
    public AgentFlowOutcome Outcome { get; set; }

    /// <summary>
    /// What the user reads at the arrow, in the language the app had when the flow was made. Empty when there is nothing to say.
    /// </summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// How often the work may take this way at most, or null when something else limits it. AI Studio sees to it, not the models.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaximumTimes { get; set; }
}