namespace AIStudio.Agents.Harnesses;

/// <summary>
/// An agent team.
/// </summary>
public interface IAgentHarness
{
    /// <summary>
    /// States what the team is, with its texts in the language the app has right now.
    /// </summary>
    /// <remarks>
    /// Called whenever somebody asks for the team, since the user may change the language meanwhile. Only the texts may
    /// differ from one call to the next.
    /// </remarks>
    public AgentHarnessDefinition GetDefinition();
}