namespace AIStudio.Agents.Harnesses;

/// <summary>
/// Supplies agent teams to the registry.
/// </summary>
/// <remarks>
/// The teams of the app are written in C#, those of plugins in Lua. The registry checks them all the same way, so a source
/// may hand over teams which the registry then rejects. It is asked whenever the registry is built, and what it answers
/// must not change until it is asked again, see AgentHarnessRegistry.Rebuild.
/// </remarks>
public interface IAgentHarnessSource
{
    /// <summary>
    /// A name for this source, used in log messages about its teams.
    /// </summary>
    public string SourceName { get; }

    /// <summary>
    /// The teams this source knows right now.
    /// </summary>
    public IReadOnlyList<IAgentHarness> GetHarnesses();
}