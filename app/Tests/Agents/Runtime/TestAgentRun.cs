using AIStudio.Agents.Runtime;
using AIStudio.Agents.Sessions;

namespace AIStudio.Tests.Agents.Runtime;

/// <summary>
/// A run of an agent team for tests, which only notes what its control tools ask for.
/// </summary>
internal sealed class TestAgentRun(params string[] controlToolIds) : IAgentRun
{
    /// <inheritdoc />
    public IReadOnlyList<string> ControlToolIds => controlToolIds;

    /// <inheritdoc />
    public IReadOnlySet<string> AllowedToolIds => new HashSet<string>(StringComparer.Ordinal);

    /// <inheritdoc />
    public AgentSessionKey SessionKey { get; init; }
}