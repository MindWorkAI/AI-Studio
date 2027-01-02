namespace AIStudio.Agents.Runtime;

/// <summary>
/// What became of a task which one role of an agent team handed to another.
/// </summary>
/// <param name="Delegation">The task.</param>
/// <param name="Outcome">How its run ended.</param>
public sealed record AgentDelegationResult(AgentDelegation Delegation, AgentReportOutcome Outcome)
{
    /// <summary>
    /// The ID of the material with the report, or null when there is none, e.g., because the provider of the role could not be reached.
    /// </summary>
    /// <remarks>
    /// The material carries everything else: the summary, what the report demands of its readers, and its sources.
    /// </remarks>
    public string? ReportId { get; init; }

    /// <summary>
    /// The IDs of the materials which the report names as worth reading.
    /// </summary>
    public IReadOnlyList<string> MaterialIds { get; init; } = [];

    /// <summary>
    /// Why there is no report, in a sentence in US English for the model. Empty when there is one.
    /// </summary>
    public string Reason { get; init; } = string.Empty;
}