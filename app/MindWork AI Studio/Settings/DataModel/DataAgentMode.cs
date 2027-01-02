using System.Linq.Expressions;

using AIStudio.Agents.Harnesses;
using AIStudio.Agents.Sessions;
using AIStudio.Provider;
using AIStudio.Tools.Pauses;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// The settings of the agent team.
/// </summary>
/// <remarks>
/// The numbers may lie beyond their limits, e.g., when somebody edited the settings file. Read them through
/// DataAgentModeExtensions, which moves them back.
/// </remarks>
/// <param name="configSelection">The managed-configuration selector.</param>
public sealed class DataAgentMode(Expression<Func<Data, DataAgentMode>>? configSelection = null)
{
    /// <summary>
    /// The limits of MaximumTokensPerSession.
    /// </summary>
    public static readonly NumberLimits<long> TOKEN_LIMITS = new(100_000, 1_000_000_000);

    /// <summary>
    /// The limits of MaximumActiveMinutesPerSession: ten minutes up to a week.
    /// </summary>
    public static readonly NumberLimits<int> ACTIVE_MINUTE_LIMITS = new(10, 10_080);

    /// <summary>
    /// The limits of MaximumSubAgentsPerSession.
    /// </summary>
    public static readonly NumberLimits<int> SUB_AGENT_LIMITS = new(1, 1_000);

    /// <summary>
    /// The limits of MaximumParallelRuns.
    /// </summary>
    public static readonly NumberLimits<int> PARALLEL_RUN_LIMITS = new(1, 10);

    /// <summary>
    /// The limits of MaximumProviderWaitMinutes: no waiting at all up to a day.
    /// </summary>
    public static readonly NumberLimits<int> PROVIDER_WAIT_MINUTE_LIMITS = new(0, 1_440);

    /// <summary>
    /// The pauses between two steps either bound may ask for: none at all, up to 300 seconds.
    /// </summary>
    public static readonly PauseLimits PAUSE_LIMITS = new(0, 300);

    /// <summary>
    /// Initializes an unmanaged instance, e.g., for the JSON deserializer.
    /// </summary>
    public DataAgentMode() : this(null)
    {
    }

    /// <summary>
    /// The ID of the team a new task starts with.
    /// </summary>
    public string DefaultHarnessId { get; set; } = ManagedConfiguration.Register(configSelection, n => n.DefaultHarnessId, AgentHarnessId.BUSINESS_TEAM.Value);

    /// <summary>
    /// The minimum confidence level of every provider which works for a team, whatever role it plays.
    /// </summary>
    public ConfidenceLevel MinimumProviderConfidence { get; set; } = ManagedConfiguration.Register(configSelection, n => n.MinimumProviderConfidence, ConfidenceLevel.NONE);

    /// <summary>
    /// The IDs of the providers the organization chose, by the team or by the role of a team, see AgentRoleProviders.
    /// </summary>
    /// <remarks>
    /// Only a configuration plugin fills this: the choices of the user go into UserProviderByRole, so that the
    /// organization may decide some roles and leave the others to the user. A plugin which locks the table fixes the
    /// entries it has, and only these; with AllowUserOverride, they are defaults which the user may change.
    /// </remarks>
    public Dictionary<string, string> ProviderByRole { get; set; } = ManagedConfiguration.Register(configSelection, n => n.ProviderByRole, new Dictionary<string, string>(StringComparer.Ordinal));

    /// <summary>
    /// The IDs of the providers the user chose, by the team or by the role of a team, see AgentRoleProviders.
    /// </summary>
    /// <remarks>
    /// The counterpart to ProviderByRole for the user, and deliberately not managed: the organization fixes single
    /// entries there, which then win over what this holds, while it leaves the rest to the user.
    /// </remarks>
    public Dictionary<string, string> UserProviderByRole { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// How much a team may use for a new task, see AgentBudget for the numbers.
    /// </summary>
    public AgentBudgetLevel BudgetLevel { get; set; } = ManagedConfiguration.Register(configSelection, n => n.BudgetLevel, AgentBudgetLevel.SMALL);

    /// <summary>
    /// How many tokens a team may use for a task at most, whatever level or numbers the user chose.
    /// </summary>
    public long MaximumTokensPerSession { get; set; } = ManagedConfiguration.Register(configSelection, n => n.MaximumTokensPerSession, 50_000_000L);

    /// <summary>
    /// How many minutes a team may work on a task at most, without the time it waits.
    /// </summary>
    public int MaximumActiveMinutesPerSession { get; set; } = ManagedConfiguration.Register(configSelection, n => n.MaximumActiveMinutesPerSession, 1_440);

    /// <summary>
    /// How many runs a team may start at most to delegate the work of a task to.
    /// </summary>
    public int MaximumSubAgentsPerSession { get; set; } = ManagedConfiguration.Register(configSelection, n => n.MaximumSubAgentsPerSession, 200);

    /// <summary>
    /// How many runs of a team work at the same time.
    /// </summary>
    public int MaximumParallelRuns { get; set; } = ManagedConfiguration.Register(configSelection, n => n.MaximumParallelRuns, 3);

    /// <summary>
    /// The lower bound of the random pause between two requests of a run, in seconds.
    /// </summary>
    /// <remarks>
    /// The pause spares a server which many people share, e.g., in an organization. Zero together with a zero upper bound
    /// means no pause.
    /// </remarks>
    public int MinimumPauseBetweenStepsSeconds { get; set; } = ManagedConfiguration.Register(configSelection, n => n.MinimumPauseBetweenStepsSeconds, 0);

    /// <summary>
    /// The upper bound of the random pause between two requests of a run, in seconds.
    /// </summary>
    public int MaximumPauseBetweenStepsSeconds { get; set; } = ManagedConfiguration.Register(configSelection, n => n.MaximumPauseBetweenStepsSeconds, 0);

    /// <summary>
    /// How many minutes a team waits for a provider which is overloaded, before the task stops and asks the user.
    /// </summary>
    /// <remarks>
    /// Every answer of the provider starts the time anew. The time does not count toward the minutes a team may work. Zero
    /// stops right away.
    /// </remarks>
    public int MaximumProviderWaitMinutes { get; set; } = ManagedConfiguration.Register(configSelection, n => n.MaximumProviderWaitMinutes, 240);

    /// <summary>
    /// Whether a team may ask for searches of the web beyond those of its approved plan.
    /// </summary>
    /// <remarks>
    /// The user confirms each of them, since its text goes to a third party. Without this, a team works with the searches of
    /// its plan only.
    /// </remarks>
    public bool AllowAdditionalSearchRequests { get; set; } = ManagedConfiguration.Register(configSelection, n => n.AllowAdditionalSearchRequests, true);

    /// <summary>
    /// Whether the pages of the agent team always show their further settings instead of keeping them folded.
    /// </summary>
    public bool AlwaysShowMoreSettings { get; set; } = ManagedConfiguration.Register(configSelection, n => n.AlwaysShowMoreSettings, false);
}