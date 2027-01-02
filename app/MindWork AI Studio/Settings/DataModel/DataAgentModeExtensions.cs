using AIStudio.Tools.Pauses;

namespace AIStudio.Settings.DataModel;

public static class DataAgentModeExtensions
{
    /// <param name="settings">The settings of the agent team.</param>
    extension(DataAgentMode settings)
    {
        /// <summary>
        /// Whether a configuration plugin locks the providers of the organization, see DataAgentMode.ProviderByRole.
        /// </summary>
        public static bool IsProviderByRoleLocked => ManagedConfiguration.TryGet(x => x.AgentMode, x => x.ProviderByRole, out var meta) && meta.IsLocked;

        /// <summary>
        /// Whether a configuration plugin locks the lower bound of the pause between two steps.
        /// </summary>
        public static bool IsMinimumPauseLocked => ManagedConfiguration.TryGet(x => x.AgentMode, x => x.MinimumPauseBetweenStepsSeconds, out var meta) && meta.IsLocked;

        /// <summary>
        /// Whether a configuration plugin locks the upper bound of the pause between two steps.
        /// </summary>
        public static bool IsMaximumPauseLocked => ManagedConfiguration.TryGet(x => x.AgentMode, x => x.MaximumPauseBetweenStepsSeconds, out var meta) && meta.IsLocked;

        /// <summary>
        /// MaximumTokensPerSession within its limits.
        /// </summary>
        public long EffectiveMaximumTokens => DataAgentMode.TOKEN_LIMITS.Clamp(settings.MaximumTokensPerSession);

        /// <summary>
        /// MaximumActiveMinutesPerSession within its limits.
        /// </summary>
        public int EffectiveMaximumActiveMinutes => DataAgentMode.ACTIVE_MINUTE_LIMITS.Clamp(settings.MaximumActiveMinutesPerSession);

        /// <summary>
        /// MaximumSubAgentsPerSession within its limits.
        /// </summary>
        public int EffectiveMaximumSubAgents => DataAgentMode.SUB_AGENT_LIMITS.Clamp(settings.MaximumSubAgentsPerSession);

        /// <summary>
        /// MaximumParallelRuns within its limits.
        /// </summary>
        public int EffectiveMaximumParallelRuns => DataAgentMode.PARALLEL_RUN_LIMITS.Clamp(settings.MaximumParallelRuns);

        /// <summary>
        /// MaximumProviderWaitMinutes within its limits.
        /// </summary>
        public TimeSpan EffectiveMaximumProviderWait => TimeSpan.FromMinutes(DataAgentMode.PROVIDER_WAIT_MINUTE_LIMITS.Clamp(settings.MaximumProviderWaitMinutes));

        /// <summary>
        /// The bounds of the pause between two steps which apply now, as the user set them and as configuration plugins
        /// lock them, cf. PauseRange.GetEffective.
        /// </summary>
        public PauseRange EffectivePauseRange => PauseRange.GetEffective(
            DataAgentMode.PAUSE_LIMITS,
            settings.MinimumPauseBetweenStepsSeconds,
            () => DataAgentMode.IsMinimumPauseLocked,
            settings.MaximumPauseBetweenStepsSeconds,
            () => DataAgentMode.IsMaximumPauseLocked);
    }
}