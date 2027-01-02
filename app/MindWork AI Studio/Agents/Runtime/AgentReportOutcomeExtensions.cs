namespace AIStudio.Agents.Runtime;

public static class AgentReportOutcomeExtensions
{
    /// <param name="outcome">The outcome.</param>
    extension(AgentReportOutcome outcome)
    {
        /// <summary>
        /// The name of the outcome in the calls and results of the tools, for the models.
        /// </summary>
        public string ArgumentName => outcome switch
        {
            AgentReportOutcome.DONE => "done",
            AgentReportOutcome.PARTIAL => "partial",
            AgentReportOutcome.APPROVED => "approved",
            AgentReportOutcome.NEEDS_CHANGES => "needs_changes",

            _ => "failed",
        };
    }

    extension(AgentReportOutcome)
    {
        /// <summary>
        /// The outcomes with which a role may end its work.
        /// </summary>
        /// <param name="isDeciding">Whether the role decides where the work goes, see AgentFlow.IsDecidedBy.</param>
        public static IReadOnlyList<AgentReportOutcome> Of(bool isDeciding) => isDeciding
            ? [AgentReportOutcome.APPROVED, AgentReportOutcome.NEEDS_CHANGES]
            : [AgentReportOutcome.DONE, AgentReportOutcome.PARTIAL, AgentReportOutcome.FAILED];
    }
}