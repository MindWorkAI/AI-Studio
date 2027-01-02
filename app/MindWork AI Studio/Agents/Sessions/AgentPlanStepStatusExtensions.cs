namespace AIStudio.Agents.Sessions;

public static class AgentPlanStepStatusExtensions
{
    /// <param name="status">The status.</param>
    extension(AgentPlanStepStatus status)
    {
        /// <summary>
        /// The name of the status in the calls and results of the tools, for the models.
        /// </summary>
        public string ArgumentName => status switch
        {
            AgentPlanStepStatus.IN_PROGRESS => "in_progress",
            AgentPlanStepStatus.DONE => "done",
            AgentPlanStepStatus.SKIPPED => "skipped",

            _ => "open",
        };

        /// <summary>
        /// Whether nobody has to do anything for the step anymore, so that the steps which depend on it may start.
        /// </summary>
        public bool IsSettled => status is AgentPlanStepStatus.DONE or AgentPlanStepStatus.SKIPPED;

        /// <summary>
        /// Whether the team may give a step with this status another one.
        /// </summary>
        /// <remarks>
        /// A step is done only after somebody worked on it, and only AI Studio says that somebody does.
        /// </remarks>
        /// <param name="next">The other status.</param>
        public bool MayBecome(AgentPlanStepStatus next) => next switch
        {
            AgentPlanStepStatus.OPEN => status is not AgentPlanStepStatus.OPEN,
            AgentPlanStepStatus.DONE => status is AgentPlanStepStatus.IN_PROGRESS,
            AgentPlanStepStatus.SKIPPED => status is AgentPlanStepStatus.OPEN or AgentPlanStepStatus.IN_PROGRESS,

            _ => false,
        };
    }
}