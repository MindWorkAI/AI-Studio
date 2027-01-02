namespace AIStudio.Agents.Runtime;

/// <summary>
/// What a run of an agent team hands in at its end.
/// </summary>
/// <remarks>
/// The texts are as the model wrote them. Whoever passes them on to another model has them filtered for prompt injections
/// first, as for every material, see NewAgentMaterial.
/// </remarks>
/// <param name="Outcome">How the run ended.</param>
/// <param name="Summary">The result in a few sentences.</param>
/// <param name="Text">The report, in Markdown.</param>
/// <param name="MaterialIds">The IDs of the materials which the report names as worth reading. All of them exist.</param>
public sealed record AgentReport(AgentReportOutcome Outcome, string Summary, string Text, IReadOnlyList<string> MaterialIds);