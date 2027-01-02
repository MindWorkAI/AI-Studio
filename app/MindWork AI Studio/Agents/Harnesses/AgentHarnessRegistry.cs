namespace AIStudio.Agents.Harnesses;

/// <summary>
/// Knows every agent team which can be chosen.
/// </summary>
/// <remarks>
/// A team whose description is not sound is left out as a whole, with the reason in the log, and never repaired: nobody
/// could tell any more what the user agreed to. It keeps the teams themselves rather than their descriptions, whose
/// texts follow the language of the app.
/// </remarks>
public sealed class AgentHarnessRegistry
{
    private readonly ILogger<AgentHarnessRegistry> logger;
    private readonly IReadOnlyList<IAgentHarnessSource> sources;
    private readonly Lock rebuildLock = new();

    /// <summary>
    /// The teams by their IDs, in the order of their sources.
    /// </summary>
    /// <remarks>
    /// Volatile, so whoever reads it after a rebuild finds the new list complete. Every method reads it once.
    /// </remarks>
    private volatile IReadOnlyList<KeyValuePair<AgentHarnessId, IAgentHarness>> harnesses = [];

    public AgentHarnessRegistry(IEnumerable<IAgentHarnessSource> sources, ILogger<AgentHarnessRegistry> logger)
    {
        this.logger = logger;

        // The teams of the app win every conflict, whatever order the sources were registered in:
        this.sources = [..sources.OrderBy(source => source is CodeAgentHarnessSource ? 0 : 1)];
        this.Rebuild();
    }

    /// <summary>
    /// Asks all sources again, e.g., after plugins were loaded or removed.
    /// </summary>
    public void Rebuild()
    {
        lock (this.rebuildLock)
            this.harnesses = this.Collect();
    }

    /// <summary>
    /// All teams, in the language of the app.
    /// </summary>
    public IReadOnlyList<AgentHarnessDefinition> GetDefinitions() => [..this.harnesses.Select(entry => entry.Value.GetDefinition())];

    /// <summary>
    /// Finds a team.
    /// </summary>
    /// <param name="harnessId">The ID of the team.</param>
    /// <returns>The team in the language of the app, or null when there is none with this ID, e.g., since its plugin is gone.</returns>
    public AgentHarnessDefinition? Find(AgentHarnessId harnessId) => this.harnesses.FirstOrDefault(entry => entry.Key == harnessId).Value?.GetDefinition();

    /// <summary>
    /// Finds the team a new task starts with.
    /// </summary>
    /// <param name="harnessId">The ID the settings name, see DataAgentMode.DefaultHarnessId.</param>
    /// <returns>The team with this ID, or else the default of the app. Null only when not even that one exists.</returns>
    public AgentHarnessDefinition? FindDefault(AgentHarnessId harnessId) => this.Find(harnessId) ?? this.Find(AgentHarnessId.BUSINESS_TEAM);

    private List<KeyValuePair<AgentHarnessId, IAgentHarness>> Collect()
    {
        var collected = new List<KeyValuePair<AgentHarnessId, IAgentHarness>>();
        foreach (var source in this.sources)
        {
            try
            {
                foreach (var harness in source.GetHarnesses())
                    this.AddIfSound(collected, source, harness);
            }
            catch (Exception exception)
            {
                this.logger.LogError(exception, "Skipping the remaining agent teams of source '{SourceName}', because it could not say which teams it has.", source.SourceName);
            }
        }

        return collected;
    }

    private void AddIfSound(List<KeyValuePair<AgentHarnessId, IAgentHarness>> collected, IAgentHarnessSource source, IAgentHarness harness)
    {
        var definition = harness.GetDefinition();
        var issues = AgentHarnessValidator.Validate(definition);
        if (issues.Count > 0)
        {
            this.logger.LogWarning("Skipping the agent team '{HarnessId}' of source '{SourceName}': {Issues}", definition.Id, source.SourceName, string.Join(' ', issues.Select(issue => issue.Description)));
            return;
        }

        if (collected.Any(entry => entry.Key == definition.Id))
        {
            this.logger.LogWarning("Skipping the agent team '{HarnessId}' of source '{SourceName}', because another team has the same ID.", definition.Id, source.SourceName);
            return;
        }

        collected.Add(new(definition.Id, harness));
    }
}