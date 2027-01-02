namespace AIStudio.Agents.Harnesses;

/// <summary>
/// One station of the flow of an agent team: a card in its diagram.
/// </summary>
public sealed class AgentFlowStation
{
    /// <summary>
    /// The ID of the station within its flow, e.g., plan_approval.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// What happens there.
    /// </summary>
    public AgentFlowStationKind Kind { get; set; }

    /// <summary>
    /// What the user reads, in the language the app had when the flow was made.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// The IDs of the roles which work there. Empty for every station where no role works.
    /// </summary>
    public List<string> RoleIds { get; set; } = [];

    /// <summary>
    /// Whether there is no regular result without this station, e.g., without the review.
    /// </summary>
    public bool IsRequired { get; set; }
}